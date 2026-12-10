# 为测试进程创建独立的配置目录，使各测试实例使用各自的数据和设置。
"""Fixture launcher: pass temporary JSON files to the application, never app env overrides."""
import hashlib, json, os, pathlib, shutil, subprocess

ROOT=pathlib.Path(__file__).resolve().parents[1]
SECTIONS={"Hosting","Kestrel","Frontend","Console","ConnectionStrings","Realtime","RateLimit","Auth","Oidc",
          "Mail","TencentSms","Files","Docs","Integrations","WeChat","WeChatPay","Logging","Maintenance","Migrations","Foundation","Telemetry","Cap","Delivery"}

def directory(settings):
    """将测试设置展开为 JSON，并在数据库旁的 launchers 目录准备独立启动配置。

    Args:
        settings: 用双下划线分隔路径的配置字典，须提供 Console__Db。

    Returns:
        包含基础配置和本地覆盖配置的工作目录。

    Raises:
        ValueError: 测试设置未提供 Console__Db。
    """
    # Test overrides use readable flattened keys; translate them into the same
    # appsettings.Local.json a deployed administrator would edit.
    entries={}
    for key,value in settings.items():
        if key=="ASPNETCORE_ENVIRONMENT": entries["Hosting__Environment"]=value
        elif key=="ASPNETCORE_URLS":entries["Kestrel__Endpoints__Http__Url"]=value
        elif key=="AllowedHosts" or key.split("__")[0] in SECTIONS:entries[key]=value
    data={}
    for key,value in entries.items():
        node=data;parts=key.split("__")
        for part in parts[:-1]: node=node.setdefault(part,{})
        node[parts[-1]]=value
    parent=pathlib.Path(entries.get("Console__Db","")).resolve().parent
    # Every fixture supplies a private absolute database path.
    if not entries.get("Console__Db"):raise ValueError("Test fixture requires Console__Db")
    stamp=hashlib.sha256(json.dumps(data,sort_keys=True).encode()).hexdigest()[:16]
    d=parent/"launchers"/stamp
    d.mkdir(parents=True,exist_ok=True)
    if not (d/"appsettings.json").is_file():
        shutil.copyfile(ROOT/"Server/appsettings.json",d/"appsettings.json")
        if (ROOT/"Server/wwwroot").is_dir():
            shutil.copytree(ROOT/"Server/wwwroot",d/"wwwroot",dirs_exist_ok=True)
        else:(d/"wwwroot").mkdir(exist_ok=True)
    overlay=d/"appsettings.Local.json"
    overlay.write_text(json.dumps(data),encoding="utf-8")
    if os.name!="nt":overlay.chmod(0o600)
    return d

def _args(argv,kw):
    """识别 Server.dll 命令，将测试环境设置转为配置文件并更新工作目录。

    Args:
        argv: 传给子进程的命令与参数序列。
        kw: 子进程启动选项，如输入、输出与工作目录。

    Returns:
        调整后的子进程关键字参数。
    """
    if any(pathlib.Path(x).name=="Server.dll" for x in argv):
        settings=kw.pop("env",{})
        kw["cwd"]=directory(settings)
    return kw
def run_app(argv,**kw):
    """使用测试配置启动命令并等待其结束。

    Args:
        argv: 传给子进程的命令与参数序列。
        **kw: 子进程启动选项，如输入、输出与工作目录。

    Returns:
        包含退出状态及所选输出的 CompletedProcess。
    """
    return subprocess.run(argv,**_args(argv,kw))
def start_app(argv,**kw):
    """使用测试配置启动后台进程，立即交还调用方管理。

    Args:
        argv: 传给子进程的命令与参数序列。
        **kw: 子进程启动选项，如输入、输出与工作目录。

    Returns:
        可用于查询、等待或终止进程的 Popen 实例。
    """
    return subprocess.Popen(argv,**_args(argv,kw))
