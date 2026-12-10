# 分别用 SQLite 和 PostgreSQL 夹具核对迁移计划、执行结果和再次运行行为。
"""Read-only plan, guarded apply, SQLite/PG snapshots and tamper tests."""
import json, os, pathlib, secrets, sqlite3, subprocess, tempfile
from contextlib import closing

ROOT=pathlib.Path(__file__).resolve().parents[1]
DOTNET=os.environ.get("DOTNET","dotnet")
DLL=ROOT/"Server/bin/Debug/net10.0/Server.dll"
BASE=json.loads((ROOT/"Server/appsettings.json").read_text(encoding="utf-8"))
POSTGRES=os.environ.get("CONSOLEKIT_TEST_POSTGRES")

def invoke(cwd,*args,code=0,stdin=None):
    """在迁移测试工作目录执行服务命令并校验成功或失败状态。

    Args:
        cwd: 含有测试配置的工作目录。
        *args: 依次传给服务端命令的参数。
        code: 0 表示命令应成功，非零表示命令应失败。
        stdin: 传给命令标准输入的文本。

    Returns:
        带有退出码及捕获输出的命令结果。

    Raises:
        AssertionError: 子进程退出状态与预期不一致。
    """
    proc=subprocess.run([DOTNET,str(DLL),*map(str,args)],cwd=cwd,input=stdin,text=True,capture_output=True)
    assert (proc.returncode==0 if code==0 else proc.returncode!=0),(args,proc.returncode,proc.stdout,proc.stderr)
    return proc

def cfg_for(cwd,postgres=None):
    """在测试工作目录写入迁移配置，可将数据库切换到指定 PostgreSQL 连接。

    Args:
        cwd: 含有测试配置的工作目录。
        postgres: 可选的 PostgreSQL 测试连接串。
    """
    cfg=json.loads(json.dumps(BASE))
    cfg["Hosting"]["Environment"]="Development"
    cfg["Migrations"]["Mode"]="Explicit"
    cfg["Console"]["Db"]="source.sqlite3"
    cfg["Console"]["KeyDirectory"]="keys"
    cfg["Files"]["Root"]="files"
    if postgres:cfg["ConnectionStrings"]["Postgres"]=postgres
    (cwd/"wwwroot").mkdir(exist_ok=True)
    (cwd/"appsettings.json").write_text(json.dumps(cfg),encoding="utf-8")

def plan(cwd,code=0):
    """运行迁移计划命令，从输出的首个左花括号起解析 JSON。

    Args:
        cwd: 含有测试配置的工作目录。
        code: 0 表示命令应成功，非零表示命令应失败。

    Returns:
        服务报告的迁移计划。
    """
    output=invoke(cwd,"schema-plan",code=code).stdout
    return json.loads(output[output.index("{"):])

def sqlite_suite(d):
    """用隔离的 SQLite 数据文件核对迁移计划、应用及失败场景。

    Args:
        d: 为数据库和配置分配的测试目录。
    """
    d.mkdir();cfg_for(d)
    p=plan(d)
    assert p["provider"]=="sqlite" and p["safeToApply"] and p["pending"]>=3
    assert not (d/"source.sqlite3").exists()
    assert not (d/"source.sqlite3.migration-lock").exists()
    blocked=invoke(d,"bootstrap","alpha","Alpha","owner@example.test",code=2)
    assert "Schema migrations pending" in blocked.stderr
    assert not (d/"source.sqlite3").exists()
    applied=invoke(d,"schema-apply")
    assert "Applied migration" in applied.stdout
    assert plan(d)["pending"]==0
    invoke(d,"bootstrap","alpha","Alpha","owner@example.test",stdin="Migration-Pass!23\n")
    with closing(sqlite3.connect(d/"source.sqlite3")) as c, c:
        ledger=c.execute("SELECT version,migration_key,checksum,applied_at FROM consolekit_schema_history ORDER BY version").fetchall()
        assert len(ledger)>=3
        owner=c.execute("SELECT id FROM accounts").fetchone()[0]
        c.execute("INSERT INTO file_assets(t,id,provider,name,bytes,created,actor,state) VALUES('alpha','asset-1','local','test.txt',3,1,?,'ready')",(owner,))
        c.execute("INSERT INTO file_assets(t,id,provider,name,bytes,created,actor,state) VALUES('alpha','object-2','oss','remote.txt',3,1,?,'ready')",(owner,))
        c.execute("INSERT INTO mfa_factors(u,secret,last_step) VALUES(?, 'fixture-envelope',1)",(owner,))
    invoke(d,"schema-apply")
    with closing(sqlite3.connect(d/"source.sqlite3")) as c, c:
        assert c.execute("SELECT version,migration_key,checksum,applied_at FROM consolekit_schema_history ORDER BY version").fetchall()==ledger
    (d/"files"/"alpha").mkdir(parents=True);(d/"files"/"alpha"/"asset-1").write_bytes(b"abc")
    (d/"keys").mkdir(exist_ok=True);(d/"keys"/"key-test.xml").write_text("<key-test/>")
    invoke(d,"backup","snapshot.sqlite3")
    invoke(d,"backup-inventory","snapshot.sqlite3","backup.json")
    manifest=json.loads((d/"backup.json").read_text())
    assert len(manifest["localFiles"])==1 and len(manifest["keyRing"])==1 and len(manifest["unverifiedRemoteObjects"])==1
    invoke(d,"backup-verify","snapshot.sqlite3","backup.json","--record")
    with closing(sqlite3.connect(d/"source.sqlite3")) as c, c:
        assert c.execute("SELECT local_count,key_count,remote_count FROM consolekit_restore_checks").fetchone()==(1,1,1)
    (d/"files"/"alpha"/"asset-1").write_bytes(b"bad")
    assert "Inventory mismatch" in invoke(d,"backup-verify","snapshot.sqlite3","backup.json",code=2).stderr
    (d/"files"/"alpha"/"asset-1").write_bytes(b"abc")
    key=d/"keys"/"key-test.xml"
    key.unlink()
    assert "key ring is missing" in invoke(d,"backup-verify","snapshot.sqlite3","backup.json",code=2).stderr
    key.write_text("<key-test/>")
    truncated=d/"snapshot-truncated.sqlite3"
    truncated.write_bytes((d/"snapshot.sqlite3").read_bytes()[:64])
    invoke(d,"backup-verify",truncated,"backup.json",code=2)
    if hasattr(os,"symlink"):
        link=d/"files"/"outside"
        try:
            link.symlink_to(key)
        except OSError:
            pass
        else:
            assert "symbolic links" in invoke(d,"backup-verify","snapshot.sqlite3","backup.json",code=2).stderr
            link.unlink()
    with closing(sqlite3.connect(d/"source.sqlite3")) as c, c:
        c.execute("ALTER TABLE roles RENAME COLUMN grants TO unexpected")
    assert not plan(d,code=2)["safeToApply"]
    assert "Missing column roles.grants" in invoke(d,"schema-apply",code=2).stderr
    with closing(sqlite3.connect(d/"source.sqlite3")) as c, c:
        assert c.execute("PRAGMA table_info(roles)").fetchall()[-1][1]=="unexpected"
        assert c.execute("SELECT email FROM accounts").fetchone()==("owner@example.test",)
    print("PASS SQLite: read-only/no-create plan, explicit startup block, fresh initialization, idempotency, drift refusal, validated local/cloud key inventory and tamper detection.")

def pg_suite(d):
    """在配置 PostgreSQL 测试连接时，使用独立数据库核对迁移流程。

    Args:
        d: 为数据库和配置分配的测试目录。
    """
    if not POSTGRES:
        return
    assert os.environ.get("CONSOLEKIT_TEST_ALLOW_DATABASE_CREATION")=="1"
    d.mkdir()
    db="consolekit_schema_"+secrets.token_hex(6)
    restored=db+"_restored"
    created=[]
    try:
        for name in [db,restored]:
            subprocess.run(["createdb","--no-password","--maintenance-db=postgres",name],check=True)
            created.append(name)
        cfg_for(d,POSTGRES.rstrip(";")+";Database="+db)
        assert plan(d)["pending"]>=3
        invoke(d,"schema-apply")
        assert plan(d)["pending"]==0
        invoke(d,"bootstrap","alpha","Alpha","owner@example.test",stdin="Migration-Pass!23\n")
        env={**os.environ,"PGDATABASE":db}
        command=["psql","--no-password","-X","-v","ON_ERROR_STOP=1","-c"]
        subprocess.run(command+["INSERT INTO file_assets(t,id,provider,name,bytes,created,actor,state) SELECT 'alpha','asset-3','local','test.txt',3,1,id,'ready' FROM accounts; INSERT INTO mfa_factors(u,secret,last_step) SELECT id,'fixture-envelope',1 FROM accounts;"],env=env,check=True,capture_output=True)
        dump=d/"data.dump"
        config=json.loads((d/"appsettings.json").read_text())
        actual_source=config["ConnectionStrings"]["Postgres"]
        config["ConnectionStrings"]["Postgres"]=POSTGRES.rstrip(";")+";Database=postgres"
        (d/"appsettings.json").write_text(json.dumps(config),encoding="utf-8")
        (d/"appsettings.Local.json").write_text(json.dumps({"connectionstrings":{"POSTGRES":actual_source}}),encoding="utf-8")
        subprocess.run(["python",str(ROOT/"ops/postgres.py"),"backup",str(dump),"--settings-dir",str(d)],env=env,check=True)
        (d/"files"/"alpha").mkdir(parents=True);(d/"files"/"alpha"/"asset-3").write_bytes(b"abc")
        (d/"keys").mkdir(exist_ok=True);(d/"keys"/"key-test.xml").write_text("<key-test/>")
        invoke(d,"backup-inventory",dump,"backup.json")
        invoke(d,"backup-verify",dump,"backup.json","--record")
        config=json.loads((d/"appsettings.json").read_text())
        config["Maintenance"]["RestoreDrillPostgres"]=POSTGRES.rstrip(";")+";Database="+restored
        (d/"appsettings.json").write_text(json.dumps(config),encoding="utf-8")
        pg_restore=["python",str(ROOT/"ops/postgres.py"),"restore-drill",str(dump),
            "--settings-dir",str(d),"--manifest",str(d/"backup.json"),"--server-dll",str(DLL)]
        wrapper_env={**env,"PATH":str(pathlib.Path(DOTNET).parent)+os.pathsep+env["PATH"]}
        # A changed local object prevents the wrapper from writing anything to the empty database.
        original=(d/"files"/"alpha"/"asset-3")
        original.write_bytes(b"bad")
        refused=subprocess.run(pg_restore,env=wrapper_env,text=True,capture_output=True)
        assert refused.returncode!=0 and "Inventory mismatch" in refused.stderr
        original.write_bytes(b"abc")
        completed=subprocess.run(pg_restore,env=wrapper_env,text=True,check=True,capture_output=True)
        assert "Backup manifest verified" in completed.stdout and "已恢复到独立演练库" in completed.stdout
        subprocess.run(command+["UPDATE consolekit_schema_history SET checksum='invalid' WHERE version=1;"],env=env,check=True,capture_output=True)
        assert not plan(d,code=2)["safeToApply"]
        assert "checksum or name mismatch" in invoke(d,"schema-apply",code=2).stderr
        print("PASS PostgreSQL: empty plan, guarded CodeFirst apply, real custom archive COPY/asset/key verification, checksum refusal, tampered manifest restore blocked and valid archive restored with precheck.")
    finally:
        for name in reversed(created):
            subprocess.run(["dropdb","--no-password","--maintenance-db=postgres","--if-exists",name],check=False)

if __name__=="__main__":
    with tempfile.TemporaryDirectory() as temp:
        p=pathlib.Path(temp)
        sqlite_suite(p/"sqlite")
        pg_suite(p/"postgres")
