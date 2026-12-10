# 读取 readiness 响应中的状态；探测失败时按邮件配置通知运维并返回失败退出码。
"""External probe using only appsettings parameters; exit 1 on failure."""
import argparse, json, smtplib, ssl, sys, urllib.request
from email.message import EmailMessage
from appsettings import DEFAULT, load

p=argparse.ArgumentParser()
p.add_argument("--settings-dir",default=DEFAULT)
args=p.parse_args()
cfg=load(args.settings_dir)
try:
    with urllib.request.urlopen(cfg["maintenance:healthurl"],timeout=int(cfg["maintenance:healthtimeoutseconds"])) as res:
        if res.status!=200 or json.loads(res.read(2048)).get("status")!="ok":
            raise ValueError("readiness failed")
except (OSError,ValueError):
    print("Console Kit readiness failed",file=sys.stderr)
    if cfg["mail:host"] and cfg["mail:from"] and cfg["maintenance:alertto"]:
        message=EmailMessage()
        message["Subject"]="[Console Kit] 健康检查失败"
        message["From"]=cfg["mail:from"];message["To"]=cfg["maintenance:alertto"]
        message.set_content("后台未通过健康检查。请查看应用和数据库日志。")
        with smtplib.SMTP(cfg["mail:host"],int(cfg["mail:port"]),timeout=int(cfg["mail:timeoutseconds"])) as smtp:
            smtp.starttls(context=ssl.create_default_context())
            if cfg["mail:user"]:smtp.login(cfg["mail:user"],cfg["mail:password"])
            smtp.send_message(message)
    raise SystemExit(1)
print("Console Kit ready")
