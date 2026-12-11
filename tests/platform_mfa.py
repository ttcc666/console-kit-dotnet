# 以平台账号验证 MFA 绑定、验证、恢复及高权限访问条件。
"""Real HTTP checks of MFA, platform tenancy and ownership transfer."""
from test_appsettings import run_app, start_app
import base64
from contextlib import closing
import hashlib
import hmac
import http.cookiejar
import json
import os
import pathlib
import socket
import sqlite3
import struct
import subprocess
import tempfile
import time
import urllib.error
import urllib.request

ROOT=pathlib.Path(__file__).resolve().parents[1]
DOTNET=os.getenv("DOTNET", "dotnet")
DLL=pathlib.Path(os.getenv("PLATFORM_BUILD_DLL",ROOT/"Server/bin/Debug/net10.0/Server.dll"))
PASSWORD="Platform-Smoke!497"


def otp(secret):
    """根据 Base32 密钥和当前 30 秒时间窗口计算 TOTP。

    Args:
        secret: 验证器注册时取得的 Base32 密钥。

    Returns:
        保留前导零的六位验证码字符串。
    """
    key=base64.b32decode(secret,casefold=True)
    digest=hmac.digest(key,struct.pack(">Q",int(time.time())//30),hashlib.sha1)
    offset=digest[-1]&15
    value=(int.from_bytes(digest[offset:offset+4],"big")&0x7fffffff)%1000000
    return f"{value:06d}"


class Browser:
    def __init__(self,base):
        """为单个测试浏览器创建独立的 Cookie 会话，并初始化请求所需的 CSRF 状态。

        Args:
            base: 测试服务的基础 URL。
        """
        self.base=base
        self.csrf=""
        self.opener=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))

    def request(self,path,method="GET",body=None,expected=200):
        """发送平台安全测试请求，为非 GET 操作附上当前 CSRF 令牌并验证状态。

        Args:
            path: 相对于测试服务根地址的请求路径。
            method: 请求使用的 HTTP 方法。
            body: 请求正文；省略时不发送业务数据。
            expected: 预期的 HTTP 状态码。

        Returns:
            解析后的 JSON；空正文返回 None。

        Raises:
            AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
        """
        headers={"Content-Type":"application/json"}
        if method!="GET":headers["X-CSRF-TOKEN"]=self.csrf
        req=urllib.request.Request(self.base+path,method=method,headers=headers,data=None if body is None else json.dumps(body).encode())
        try: response=self.opener.open(req,timeout=10)
        except urllib.error.HTTPError as error:response=error
        with response:
            text=response.read().decode()
            assert response.status==expected,(method,path,expected,response.status,text)
            return json.loads(text) if text else None

    def refresh(self):
        """从 /api/csrf 读取当前会话令牌，供后续写请求使用。"""
        self.csrf=self.request("/api/csrf")["token"]

    def login(self,email):
        """使用测试密码登录指定邮箱，并刷新登录后的 CSRF 令牌。

        Args:
            email: 参与测试的账号邮箱。
        """
        self.refresh()
        self.request("/api/login","POST",{"email":email,"password":PASSWORD},204)
        self.refresh()

    def enroll(self):
        """使用当前 TOTP 确认注册，检查八个恢复码及会话验证状态。

        Returns:
            验证器密钥、当期验证码和恢复码列表。
        """
        setup=self.request("/api/security/enroll/start","POST",{"password":PASSWORD})
        current=otp(setup["secret"])
        codes=self.request("/api/security/enroll/confirm","POST",{"code":current})["recoveryCodes"]
        self.refresh()
        assert len(codes)==8
        assert self.request("/api/security/status")["verified"] is True
        return setup["secret"], current, codes


def test():
    """使用独立测试服务验证 MFA、平台租户访问和所有权转移流程。

    Raises:
        SystemExit: 未找到配置的服务端程序集。
    """
    if not DLL.is_file():
        raise SystemExit("Build Server first or set PLATFORM_BUILD_DLL.")
    with tempfile.TemporaryDirectory() as tmp:
        tmp=pathlib.Path(tmp)
        env={"ASPNETCORE_ENVIRONMENT":"Development","Console__Db":str(tmp/"platform.sqlite3"),
             "Console__KeyDirectory":str(tmp/"keys")}
        for key in ("Console__Postgres", "Console__PostgresConnection", "CONSOLE_POSTGRES", "ConnectionStrings__Console"):
            env.pop(key,None)
        def command(*args,stdin=None):
            """使用测试目录的配置执行平台管理命令，并检查进程成功退出。

            Args:
                *args: 依次传给服务端命令的参数。
                stdin: 传给命令标准输入的文本。
            """
            run_app([DOTNET,str(DLL),*args],input=stdin,text=True,check=True,cwd=ROOT/"Server",env=env)
        command("bootstrap","alpha","Alpha","owner-a@example.test",stdin=PASSWORD+"\n")
        command("bootstrap","beta","Beta","owner-b@example.test",stdin=PASSWORD+"\n")
        command("platform-admin","owner-a@example.test")
        # ASP.NET Identity V2 fixture. Login must upgrade it without invalidating other sessions.
        salt = os.urandom(16)
        legacy = base64.b64encode(b'\0' + salt + hashlib.pbkdf2_hmac('sha1', PASSWORD.encode(), salt, 1000, 32)).decode()
        with closing(sqlite3.connect(tmp/"platform.sqlite3")) as sql, sql:
            prior_version = sql.execute("SELECT version FROM accounts WHERE email=?", ("owner-a@example.test",)).fetchone()[0]
            sql.execute("UPDATE accounts SET hash=? WHERE email=?", (legacy, "owner-a@example.test"))
        with socket.socket() as sock:
            sock.bind(("127.0.0.1",0))
            port=sock.getsockname()[1]
        base=f"http://127.0.0.1:{port}"
        env["ASPNETCORE_URLS"]=base
        with open(tmp/"server.log","w+") as log:
            server=start_app([DOTNET,str(DLL)],cwd=ROOT/"Server",env=env,stdout=log,stderr=log)
            try:
                for attempt in range(100):
                    try:
                        if Browser(base).request("/healthz")["status"]=="ok": break
                    except (OSError,ValueError):time.sleep(.1)
                else:raise AssertionError("server not ready")
                a=Browser(base)
                a.login("owner-a@example.test")
                with closing(sqlite3.connect(tmp/"platform.sqlite3")) as sql:
                    upgraded, version = sql.execute("SELECT hash,version FROM accounts WHERE email=?", ("owner-a@example.test",)).fetchone()
                assert base64.b64decode(upgraded)[0] == 1 and version == prior_version
                state=a.request("/api/security/status")
                assert state["required"] and not state["enrolled"] and state["platformAdmin"]
                assert a.request("/api/t/alpha/context",expected=428)["code"]=="mfa_enrollment_required"
                a.request("/api/security/enroll/start","POST",{"password":"incorrect"},400)
                secret,current,codes=a.enroll()
                with closing(sqlite3.connect(tmp/"platform.sqlite3")) as sql, sql:
                    assert secret not in sql.execute("SELECT secret FROM mfa_factors").fetchone()[0]
                    assert codes[0] not in " ".join(x[0] for x in sql.execute("SELECT digest FROM mfa_recovery"))
                assert len(a.request("/api/platform/tenants")["items"])==2
                b=Browser(base)
                b.login("owner-b@example.test")
                b.enroll()
                b.request("/api/platform/tenants",expected=403)
                assert a.request("/api/platform/tenants","POST",{"slug":"gamma","name":"Gamma","ownerEmail":"owner-b@example.test"},201)["id"]=="gamma"
                b.request("/api/t/gamma/context")
                invite=a.request("/api/t/alpha/invite","POST",{"email":"owner-b@example.test"})["path"].split("=",1)[1]
                b.request("/api/invite/accept","POST",{"token":invite})
                candidate=next(x for x in a.request("/api/t/alpha/ownership")["items"] if x["email"]=="owner-b@example.test")
                assert candidate["enrolled"] and not candidate["owner"]
                a.request("/api/t/alpha/ownership","POST",{"memberId":candidate["id"]},204)
                a.request("/api/t/alpha/ownership",expected=403)
                b.request("/api/t/alpha/ownership")
                a.request("/api/platform/tenants/gamma","PUT",{"name":"Gamma","active":False},204)
                b.request("/api/t/gamma/context",expected=404)
                b.request("/api/t/alpha/context")
                a.request("/api/platform/tenants/gamma","PUT",{"name":"Gamma renamed","active":True},204)
                b.request("/api/t/gamma/context")

                other=Browser(base)
                other.login("owner-a@example.test")
                assert other.request("/api/platform/tenants",expected=428)["code"]=="mfa_verification_required"
                other.request("/api/security/verify","POST",{"code":current},400) # OTP used on enrollment
                other.request("/api/security/verify","POST",{"code":codes[0]},204)
                other.refresh()
                assert other.request("/api/security/status")["verified"]
                other.request("/api/security/verify","POST",{"code":codes[0]},400) # recovery codes are single use

                # Dynamic MFA toggle tests
                b.request("/api/platform/security",expected=403)
                b.request("/api/platform/security","PUT",{"mfaRequired":False},403)
                assert a.request("/api/platform/security")["mfaRequired"] is True
                assert a.request("/api/platform/security","PUT",{"mfaRequired":False})["mfaRequired"] is False

                # Create an unenrolled user via invitation while MFA is disabled
                unenrolled_invite=b.request("/api/t/gamma/invite","POST",{"email":"unenrolled@example.test"})["path"].split("=",1)[1]
                u=Browser(base)
                u.refresh()
                u.request("/api/invite/accept","POST",{"token":unenrolled_invite,"password":PASSWORD})
                u.refresh()
                assert u.request("/api/security/status")["mfaEnabled"] is False

                # Platform admin logs in with password only (no MFA verification) and performs sensitive operations
                no_mfa_admin=Browser(base)
                no_mfa_admin.login("owner-a@example.test")
                admin_status=no_mfa_admin.request("/api/security/status")
                assert admin_status["mfaEnabled"] is False and admin_status["required"] is False and admin_status["verified"] is False
                assert len(no_mfa_admin.request("/api/platform/tenants")["items"])==3
                assert no_mfa_admin.request("/api/platform/tenants","POST",{"slug":"delta","name":"Delta","ownerEmail":"unenrolled@example.test"},201)["id"]=="delta"
                no_mfa_admin.request("/api/platform/tenants/delta","PUT",{"name":"Delta updated","active":True},204)
                # Ownership transfer to an unenrolled member succeeds without recent MFA
                candidate_u=next(x for x in b.request("/api/t/gamma/ownership")["items"] if x["email"]=="unenrolled@example.test")
                assert not candidate_u["enrolled"]
                b.request("/api/t/gamma/ownership","POST",{"memberId":candidate_u["id"]},204)
                # Re-enable MFA policy and verify immediate enforcement
                assert no_mfa_admin.request("/api/platform/security","PUT",{"mfaRequired":True})["mfaRequired"] is True
                assert no_mfa_admin.request("/api/platform/tenants",expected=428)["code"]=="mfa_verification_required"
                assert no_mfa_admin.request("/api/t/alpha/context",expected=428)["code"]=="mfa_verification_required"
                with closing(sqlite3.connect(tmp/"platform.sqlite3")) as sql:
                    policy_audits=sql.execute("SELECT count(*) FROM audit WHERE action='platform.mfa_policy_updated'").fetchone()[0]
                    assert policy_audits==2
                print("PASS: MFA enrollment, encrypted seed, login gate, TOTP replay, recovery, platform guard, tenant suspension/reactivation, ownership handoff, dynamic MFA toggle.")
            except BaseException:
                log.seek(0)
                print(log.read()[-7000:])
                raise
            finally:
                server.terminate()
                try:server.wait(timeout=8)
                except subprocess.TimeoutExpired:server.kill();server.wait()


if __name__=="__main__":
    test()
