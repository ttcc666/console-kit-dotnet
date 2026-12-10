# 为 PostgreSQL 客户端准备临时凭据文件，备份发布和恢复演练都从这里启动。
"""Backup/isolated restore using application JSON configuration, without CLI passwords."""
import argparse, os, re, shutil, subprocess, tempfile
from pathlib import Path
from appsettings import DEFAULT, load

CONNECTION_FIELD=re.compile(r"""\s*([^=;]+)=\s*(?:"((?:""|[^"])*)"|'((?:''|[^'])*)'|([^;]*?))\s*(?:;|$)""")
def parse(value):
    """解析维护工具使用的 PostgreSQL 连接串并校验主机、数据库名、端口与 TLS 模式。

    Args:
        value: PostgreSQL 维护连接串。

    Returns:
        供客户端环境变量和凭据文件使用的连接参数字典。

    Raises:
        SystemExit: 连接串格式无效、参数缺失，或指定了维护工具不支持的主机、库名或 SSL 模式。
    """
    result={}
    offset=0
    while offset<len(value):
        match=CONNECTION_FIELD.match(value,offset)
        if not match:raise SystemExit("无法解析 PostgreSQL 连接串。不要在连接串外追加命令。")
        key,double,single,raw=match.groups()
        part=double.replace('""','"') if double is not None else single.replace("''","'") if single is not None else (raw or "").strip()
        result[key.strip().replace(" ","").lower()]=part
        offset=match.end()
    host=result.get("host") or result.get("server")
    user=result.get("username") or result.get("user") or result.get("userid")
    database=result.get("database")
    port=result.get("port","5432")
    if not host or not database or not user or not port.isdigit() or not 1<=int(port)<=65535:
        raise SystemExit("维护连接串必须明确配置 Host、Database、Username 和有效的 Port。")
    if not re.fullmatch(r"[A-Za-z0-9_.-]{1,63}",database):
        raise SystemExit("维护操作仅支持明确的普通库名，不能在库名中传入连接串。")
    if any(x in host for x in (",","\n","\r")):
        raise SystemExit("维护工具仅支持一个明确的 PostgreSQL 主机。")
    # A pgpass line would otherwise split on a newline.
    if any("\n" in x or "\r" in x for x in (host,user,database,result.get("password",""))):
        raise SystemExit("PostgreSQL 维护凭据不能包含换行。")
    mode=result.get("sslmode","Prefer").replace("-","").lower()
    mode={"disable":"disable","allow":"allow","prefer":"prefer","require":"require","verifyca":"verify-ca","verifyfull":"verify-full"}.get(mode)
    if not mode:raise SystemExit("不支持的 SSL Mode。")
    return {"host":host,"user":user,"database":database,"port":port,"mode":mode,
            "root":result.get("rootcertificate"),"password":result.get("password","")}

def esc(value):
    """转义 pgpass 字段中的反斜杠与冒号。

    Args:
        value: 密码文件的单个字段值。

    Returns:
        可直接写入密码文件一个字段的文本。
    """
    return value.replace("\\","\\\\").replace(":","\\:")
def make_runner(db,temp):
    """在临时目录配置 pgpass，并为后续 PostgreSQL 工具构建连接环境。

    Args:
        db: 已解析的 PostgreSQL 连接参数。
        temp: 保存临时凭据的目录。

    Returns:
        使用该连接环境启动子进程的函数。
    """
    # Only the libpq child sees this one-shot file; no credentials in command
    # arguments, no operator-provided PG* overrides, never modify os.environ.
    env={k:v for k,v in os.environ.items() if not k.upper().startswith("PG")}
    password_path=Path(temp)/"credentials.pgpass"
    password_path.write_text(":".join(esc(db[k]) for k in ("host","port","database","user","password"))+"\n",encoding="utf-8")
    password_path.chmod(0o600)
    env.update({"PGHOST":db["host"],"PGPORT":db["port"],"PGUSER":db["user"],"PGDATABASE":db["database"],
                "PGSSLMODE":db["mode"],"PGPASSFILE":str(password_path)})
    if db["root"]:env["PGSSLROOTCERT"]=db["root"]
    def run(*argv,quiet=False,text=False,capture=False):
        """在已配置凭据的环境中执行 PostgreSQL 客户端命令并检查退出码。

        Args:
            *argv: 传给子进程的命令与参数序列。
            quiet: 是否将标准输出重定向至空设备。
            text: 是否以文本模式读取输出。
            capture: 是否捕获标准输出。

        Returns:
            已结束的子进程结果，捕获输出时包含标准输出。

        Raises:
            subprocess.CalledProcessError: PostgreSQL 工具以非零状态退出。
        """
        return subprocess.run(argv,env=env,check=True,stdout=subprocess.DEVNULL if quiet else subprocess.PIPE if capture else None,
                              text=text)
    return run

def main():
    """根据维护子命令创建备份或将备份恢复到单独的空数据库。

    Raises:
        SystemExit: 备份已存在、恢复目标不为空、源与目标相同，或输入文件未通过检查。
    """
    p=argparse.ArgumentParser()
    p.add_argument("action",choices=("backup","restore-drill"));p.add_argument("archive",type=Path)
    p.add_argument("--settings-dir",default=DEFAULT)
    p.add_argument("--manifest",type=Path,help="Optional verified sidecar. If passed, verify all backup assets before opening the restore target.")
    p.add_argument("--files-root",type=Path)
    p.add_argument("--key-root",type=Path)
    p.add_argument("--server-dll",type=Path,default=DEFAULT/"bin/Debug/net10.0/Server.dll")
    a=p.parse_args()
    if any((a.files_root,a.key_root)) and not (a.manifest and a.files_root and a.key_root):
        p.error("--files-root and --key-root require each other and --manifest")
    if a.action!="restore-drill" and a.manifest:
        p.error("--manifest is a restore-drill precheck (run app backup-inventory to create a manifest)")
    cfg=load(a.settings_dir)
    source=parse(cfg.get("connectionstrings:postgres",""))
    archive=a.archive.absolute()
    with tempfile.TemporaryDirectory(prefix="consolekit-pg-") as temp:
        if a.action=="backup":
            if archive.exists() or archive.is_symlink():raise SystemExit("拒绝覆盖已有备份。")
            with tempfile.TemporaryDirectory(prefix=".consolekit-backup-",dir=archive.parent) as staging:
                staged=Path(staging)/"archive.dump"
                run=make_runner(source,temp)
                run("pg_dump","--no-password","--format=custom","--no-owner","--no-privileges",
                    "--exclude-table-data=auth_sessions","--exclude-table-data=mfa_pending","--exclude-table-data=mfa_attempts",
                    "--file="+str(staged))
                run("pg_restore","--list",str(staged),quiet=True)
                staged.chmod(0o600)
                # Atomic no-replace handoff on the same filesystem.
                # 将已验证的暂存件链接到最终名称；同名备份已存在时，文件系统会拒绝覆盖。
                os.link(staged,archive)
            print("已创建并校验备份。");return
        target=parse(cfg.get("maintenance:restoredrillpostgres",""))
        if target["database"].casefold()==source["database"].casefold():
            raise SystemExit("恢复演练必须使用一个不同名称、预先创建的空库。")
        if not archive.is_file() or archive.is_symlink():raise SystemExit("备份文件无效或为符号链接。")
        if a.manifest:
            # Verify exactly the private bytes pg_restore later opens, even if the supplied
            # source path is replaced or rewritten between validation and restoration.
            verified_archive=Path(temp)/"verified-archive.dump"
            shutil.copyfile(archive,verified_archive)
            verified_archive.chmod(0o600)
            archive=verified_archive
            command=["dotnet",str(a.server_dll.resolve()),"backup-verify",str(archive),str(a.manifest.resolve())]
            if a.files_root:command.extend([str(a.files_root.resolve()),str(a.key_root.resolve())])
            subprocess.run(command,cwd=Path(a.settings_dir).resolve(),check=True)
        else:
            print("未提供完整清单：本次仅验证数据库恢复，不验证对象文件或密钥环。")
        run=make_runner(target,temp)
        check=run("psql","--no-password","-X","-qAt","-v","ON_ERROR_STOP=1","--command",
            "SELECT count(*) FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname NOT IN ('pg_catalog','information_schema') AND left(n.nspname,3) <> 'pg_' AND c.relkind IN ('r','p','S','v','m','f');",
            text=True,capture=True)
        if check.stdout.strip()!="0":raise SystemExit("恢复目标不为空；拒绝覆盖。")
        run("pg_restore","--no-password","--dbname="+target["database"],"--no-owner","--no-privileges","--single-transaction","--exit-on-error","--",str(archive))
        run("psql","--no-password","-X","-v","ON_ERROR_STOP=1","--command",
            "SELECT count(*) AS tenants FROM public.tenants; SELECT count(*) AS memberships FROM public.members; SELECT count(*) AS audit_rows FROM public.audit;")
        print("已恢复到独立演练库，请启动隔离应用核验。")
if __name__=="__main__":main()
