# 在隔离目录演练备份与恢复，覆盖快照发布中断和清单校验失败。
"""Offline recovery uses a private database, key ring and local storage."""
from contextlib import closing
import json
import pathlib
import sqlite3
import tempfile

from migrations import cfg_for, invoke


def test_offline_recovery(tmp_path):
    """在独立临时目录执行离线恢复场景，并核对恢复操作的结果。

    Args:
        tmp_path: 仅供本次恢复测试使用的临时目录。
    """
    root=tmp_path
    cfg_for(root)
    cfg=json.loads((root/"appsettings.json").read_text())
    files=root/cfg["Files"]["Root"]/"alpha"
    files.mkdir(parents=True)
    invoke(root,"schema-apply")
    invoke(root,"bootstrap","alpha","Alpha","owner@example.test",stdin="Example-Pass-42!\n")
    key="1"*32
    with closing(sqlite3.connect(root/"source.sqlite3")) as db, db:
        actor=db.execute("SELECT id FROM accounts").fetchone()[0]
        for number,state in enumerate(("uploading","failed","deleting","ready"),1):
            db.execute("INSERT INTO file_assets(t,id,provider,name,bytes,created,actor,state) VALUES('alpha',?,'local','asset',3,1,?,?)",
                       (str(number),actor,state))
            if number!=2:
                (files/str(number)).write_bytes(b"abc")
        db.execute("INSERT INTO integration_deliveries(t,channel,request_id,actor,payload_hash,status,created) VALUES('alpha','mail',?,?,?,'submitting',1)",
                   (key,actor,"fixture"))
    assert len(json.loads(invoke(root,"files-pending").stdout))==3
    # A storage failure must leave the pending row available for a retry.
    (files/"1").unlink()
    (files/"1").mkdir()
    invoke(root,"files-recover","alpha","1",code=2)
    assert len(json.loads(invoke(root,"files-pending").stdout))==3
    (files/"1").rmdir()
    (files/"1").write_bytes(b"abc")
    for number in ("1","2","3"):
        invoke(root,"files-recover","alpha",number)
        invoke(root,"files-recover","alpha",number)
        assert not (files/number).exists()
    assert not json.loads(invoke(root,"files-pending").stdout)
    invoke(root,"files-recover","alpha","4",code=2)
    assert (files/"4").read_bytes()==b"abc"
    with closing(sqlite3.connect(root/"source.sqlite3")) as db, db:
        db.execute("INSERT INTO mfa_attempts(u,window_start,attempts) VALUES(?,1,1)",(actor,))
        db.execute("""CREATE TRIGGER interrupt_cleanup BEFORE DELETE ON mfa_attempts
                      BEGIN SELECT RAISE(ABORT,'stop backup'); END""")
    invoke(root,"backup","incomplete.sqlite3",code=2)
    assert not (root/"incomplete.sqlite3").exists()
    with closing(sqlite3.connect(root/"source.sqlite3")) as db, db:
        db.execute("DROP TRIGGER interrupt_cleanup")
    invoke(root,"backup","snapshot.sqlite3")
    original=(root/"snapshot.sqlite3").read_bytes()
    invoke(root,"backup","snapshot.sqlite3",code=2)
    assert (root/"snapshot.sqlite3").read_bytes()==original
    with closing(sqlite3.connect(root/"snapshot.sqlite3")) as db:
        assert db.execute("SELECT count(*) FROM mfa_attempts").fetchone()==(0,)
    with closing(sqlite3.connect(root/"source.sqlite3")) as db:
        assert db.execute("SELECT count(*) FROM mfa_attempts").fetchone()==(1,)
        with closing(sqlite3.connect(root/"unsanitized.sqlite3")) as copy:
            db.backup(copy)
    refusal=invoke(root,"backup-inventory","unsanitized.sqlite3","invalid.json",code=2)
    assert "session or pending MFA data" in refusal.stderr and not (root/"invalid.json").exists()
    invoke(root,"backup-inventory","snapshot.sqlite3","snapshot.json")
    invoke(root,"backup-verify","snapshot.sqlite3","snapshot.json")
    assert json.loads(invoke(root,"notify-pending").stdout)[0]["RequestId"]==key
    for _ in range(2):
        invoke(root,"notify-reconcile","alpha","mail",key,"accepted")
    invoke(root,"notify-reconcile","alpha","mail",key,"rejected",code=2)
    with closing(sqlite3.connect(root/"source.sqlite3")) as db:
        assert db.execute("SELECT sum(bytes) FROM file_assets").fetchone()==(3,)
        assert db.execute("SELECT count(*) FROM audit WHERE action='files.recovered'").fetchone()==(3,)
        assert db.execute("SELECT status FROM integration_deliveries").fetchone()==("accepted",)
        assert db.execute("SELECT count(*) FROM audit WHERE action='integration.mail_reconciled_accepted'").fetchone()==(1,)


if __name__=="__main__":
    with tempfile.TemporaryDirectory() as tmp:
        test_offline_recovery(pathlib.Path(tmp))
    print("PASS: interrupted files, idempotent recovery, backup inventory, external delivery reconciliation")
