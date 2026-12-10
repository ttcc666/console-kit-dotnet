# 从空目录启动应用并执行安装相关命令，核对首次运行行为。
"""The clean release never adopts an older or unmarked database."""
from contextlib import closing
import json
import pathlib
import sqlite3
import subprocess
import tempfile

from invites import APP, DOTNET, PASSWORD
from test_appsettings import run_app


def invoke(work, *args, expected=0, password=None):
    """在新安装测试工作目录运行命令并比对确切退出码。

    Args:
        work: 保存新安装测试配置的工作目录。
        *args: 依次传给服务端命令的参数。
        expected: 预期的准确进程退出码。
        password: 可选的密码，通过标准输入交给命令。

    Returns:
        包含标准输出、标准错误和退出码的子进程结果。

    Raises:
        AssertionError: 子进程退出状态与预期不一致。
    """
    cfg={"Console__Db":str(work/"fixture.sqlite3"),"Console__KeyDirectory":str(work/"keys"),
         "Console__JobsEnabled":False}
    result=run_app([DOTNET,str(APP),*args],env=cfg,input=password,text=True,capture_output=True)
    assert result.returncode==expected,(args,result.returncode,result.stderr,result.stdout)
    return result


with tempfile.TemporaryDirectory() as tmp:
    work=pathlib.Path(tmp)
    old=work/"old"; old.mkdir()
    old_db=old/"fixture.sqlite3"
    with closing(sqlite3.connect(old_db)) as c, c:
        c.executescript("CREATE TABLE accounts(id TEXT PRIMARY KEY); CREATE TABLE tenants(id TEXT PRIMARY KEY); INSERT INTO tenants VALUES('retained');")
    before=old_db.read_bytes()
    reply=invoke(old,"schema-plan",expected=2)
    assert "empty database" in " ".join(json.loads(reply.stdout)["errors"])
    assert "empty database" in invoke(old,"schema-apply",expected=2).stderr
    assert old_db.read_bytes()==before
    assert "Unknown maintenance command" in invoke(old,"migrate-sqlite","none",expected=2).stderr
    assert old_db.read_bytes()==before

    fresh=work/"fresh"; fresh.mkdir()
    empty=fresh/"fixture.sqlite3"
    assert json.loads(invoke(fresh,"schema-plan").stdout)["pending"]>0 and not empty.exists()
    invoke(fresh,"schema-apply")
    interrupted=work/"interrupted"; interrupted.mkdir()
    fixture=interrupted/"fixture.sqlite3"
    with closing(sqlite3.connect(empty)) as source, closing(sqlite3.connect(fixture)) as target, target:
        target.execute(source.execute("SELECT sql FROM sqlite_master WHERE name='consolekit_schema_history'").fetchone()[0])
        target.execute("CREATE TRIGGER interrupt BEFORE INSERT ON consolekit_schema_history BEGIN SELECT RAISE(ABORT,'interrupt'); END")
    invoke(interrupted,"schema-apply",expected=2)
    with closing(sqlite3.connect(fixture)) as target, target:
        assert target.execute("SELECT count(*) FROM sqlite_master WHERE name='tenants'").fetchone()==(0,)
        target.execute("DROP TRIGGER interrupt")
    invoke(interrupted,"schema-apply")
    invoke(fresh,"bootstrap","new-tenant","Fresh Tenant","fresh@example.test",password=PASSWORD+"\n")
    assert json.loads(invoke(fresh,"schema-plan").stdout)["pending"]==0
    with closing(sqlite3.connect(empty)) as c, c:
        assert c.execute("SELECT migration_key FROM consolekit_schema_history ORDER BY version").fetchone()==("initial-clean-install",)
        assert c.execute("SELECT state,plan FROM tenant_lifecycle WHERE t='new-tenant'").fetchone()==("active","standard")
        assert int(c.execute("SELECT seq FROM audit WHERE action='tenant.bootstrap'").fetchone()[0])>2**53
        c.execute("UPDATE consolekit_schema_history SET migration_key='adopt-legacy-schema' WHERE version=1")
    before=empty.read_bytes()
    assert "does not adopt older installations" in invoke(fresh,"schema-apply",expected=2).stderr
    assert empty.read_bytes()==before

print("PASS: fresh schema, Snowflake keys and bootstrap; old/unmarked databases refused without changes")
