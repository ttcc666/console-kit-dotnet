# 验证失败日志的租户可见范围、脱敏输出以及向本地索引服务投递。
"""Real HTTP + local Elasticsearch-compatible fixture. No external service contacted."""
from test_appsettings import run_app, start_app
import base64
from contextlib import closing
import hmac
import http.cookiejar
import http.server
import json
import os
import pathlib
import socket
import sqlite3
import struct
import subprocess
import tempfile
import threading
import time
import urllib.error
import urllib.parse
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[1]
DLL = ROOT / "Server/bin/Debug/net10.0/Server.dll"
DOTNET = os.getenv("DOTNET", "dotnet")
PASSWORD = "Fixture-Pass-2026!"
MARKER = "SECRET-TEST-MARKER-DO-NOT-LOG"


def totp(secret):
    """根据 Base32 密钥和当前 30 秒时间窗口计算 TOTP。

    Args:
        secret: 验证器注册时取得的 Base32 密钥。

    Returns:
        保留前导零的六位验证码字符串。
    """
    key = base64.b32decode(secret + "=" * (-len(secret) % 8))
    d = hmac.digest(key, struct.pack(">Q", int(time.time()) // 30), "sha1")
    p = d[-1] & 15
    return f"{(int.from_bytes(d[p:p+4], 'big') & 0x7fffffff) % 1000000:06d}"


class Browser:
    def __init__(self, base):
        """为单个测试浏览器创建独立的 Cookie 会话，并初始化请求所需的 CSRF 状态。

        Args:
            base: 测试服务的基础 URL。
        """
        self.base = base
        self.csrf = ""
        self.http = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))

    def call(self, path, method="GET", payload=None, status=200, send_csrf=True):
        """发送日志测试请求，按指定状态核对响应并按内容类型解码。

        Args:
            path: 相对于测试服务根地址的请求路径。
            method: 请求使用的 HTTP 方法。
            payload: 要发送的请求正文。
            status: 操作预期的 HTTP 响应码。
            send_csrf: 是否为写操作添加当前会话的 CSRF 令牌。

        Returns:
            解析后的 JSON 或原始字节。

        Raises:
            AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
        """
        data = json.dumps(payload).encode() if payload is not None else None
        headers = {"Content-Type": "application/json"} if data is not None else {}
        if method != "GET" and send_csrf:
            headers["X-CSRF-TOKEN"] = self.csrf
        req = urllib.request.Request(self.base + path, data=data, method=method, headers=headers)
        try:
            response = self.http.open(req, timeout=10)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            body = response.read()
            assert response.status == status, (path, response.status, body[:300])
            return json.loads(body) if body and response.headers.get("Content-Type", "").startswith("application/json") else body

    def login(self, email):
        """以指定邮箱登录日志测试实例，完成 TOTP 绑定并更新 CSRF 令牌。

        Args:
            email: 参与测试的账号邮箱。
        """
        self.csrf = self.call("/api/csrf")["token"]
        self.call("/api/login", "POST", {"email": email, "password": PASSWORD}, 204)
        self.csrf = self.call("/api/csrf")["token"]
        secret = self.call("/api/security/enroll/start", "POST", {"password": PASSWORD})["secret"]
        self.call("/api/security/enroll/confirm", "POST", {"code": totp(secret)})
        self.csrf = self.call("/api/csrf")["token"]


indexed = []


class SearchFixture(http.server.BaseHTTPRequestHandler):
    def respond(self, status, value):
        """写入 Elasticsearch 兼容响应的状态、产品头和 JSON 长度；HEAD 省略正文。

        Args:
            status: 模拟服务发出的 HTTP 状态码。
            value: 将序列化为 JSON 的响应对象。
        """
        payload = json.dumps(value).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("X-Elastic-Product", "Elasticsearch")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        if self.command != "HEAD":
            self.wfile.write(payload)

    def do_GET(self):
        """写入模拟 Elasticsearch 节点的集群标识、版本号及产品信息。"""
        self.respond(200, {
            "name": "fixture", "cluster_name": "fixture", "cluster_uuid": "c",
            "version": {"number": "7.17.5", "build_flavor": "default", "build_type": "docker",
                        "build_hash": "fixture", "build_date": "2022-01-01", "build_snapshot": False,
                        "lucene_version": "8.11.1", "minimum_wire_compatibility_version": "6.8.0",
                        "minimum_index_compatibility_version": "6.0.0-beta1"},
            "tagline": "You Know, for Search",
        })

    def do_HEAD(self):
        """复用节点元数据响应逻辑，仅发送响应头供客户端探测。"""
        self.do_GET()

    def do_PUT(self):
        """读取并记录索引路径和 JSON 文档，响应 Elasticsearch 风格的创建结果。"""
        path = urllib.parse.urlsplit(self.path).path
        count = int(self.headers.get("Content-Length", "0"))
        body = json.loads(self.rfile.read(count))
        indexed.append((path, body))
        self.respond(201, {"_index": "consolekit-failures", "_id": path.rsplit("/", 1)[-1],
                           "_version": 1, "result": "created", "_seq_no": 0, "_primary_term": 1,
                           "_shards": {"total": 1, "successful": 1, "failed": 0}})

    do_POST = do_PUT

    def log_message(self, *_):
        """忽略本地索引测试服务器的访问日志，使测试输出仅包含待验证信息。

        Args:
            *_: 基类传入的日志格式和参数，在测试服务内忽略。
        """
        return


with tempfile.TemporaryDirectory() as directory, http.server.ThreadingHTTPServer(("127.0.0.1", 0), SearchFixture) as search:
    thread = threading.Thread(target=search.serve_forever, daemon=True)
    thread.start()
    try:
        work = pathlib.Path(directory)
        db = work / "fixtures.sqlite3"
        environ = { "ASPNETCORE_ENVIRONMENT": "Development", "Console__Db": str(db),
                   "Console__KeyDirectory": str(work / "keys"), "Console__JobsEnabled": "false",
                   "Logging__Elasticsearch__Enabled": "true", "Logging__Elasticsearch__AllowHttpLoopback": "true",
                   "Logging__Elasticsearch__Endpoint": f"http://127.0.0.1:{search.server_address[1]}"}
        environ.pop("ConnectionStrings__Postgres", None)
        environ.pop("Logging__Elasticsearch__ApiKeyId", None)
        environ.pop("Logging__Elasticsearch__ApiKey", None)
        environ["Logging__Elasticsearch__Index"] = "consolekit-failures"
        environ["Logging__Elasticsearch__CompatibilityMode"] = "false"
        for t in ("alpha", "beta"):
            run_app([DOTNET, str(DLL), "bootstrap", t, t, f"{t}@fixture.test"],
                           cwd=ROOT/"Server", env=environ, input=PASSWORD+"\n", text=True, check=True)
        run_app([DOTNET, str(DLL), "platform-admin", "alpha@fixture.test"],
                       cwd=ROOT/"Server", env=environ, check=True)
        with closing(sqlite3.connect(db)) as c, c:
            c.execute("""INSERT INTO failure_events(id,t,occurred_at,level,category,event_name,trace_id,route_pattern,status_code)
                         VALUES('retention-startup','alpha',1,'warning','test','expired','fixture','/test',400)""")
        with socket.socket() as s:
            s.bind(("127.0.0.1", 0))
            base = f"http://127.0.0.1:{s.getsockname()[1]}"
        with open(work/"server.log", "w+") as log:
            proc = start_app([DOTNET, str(DLL)], cwd=ROOT/"Server", env={**environ, "ASPNETCORE_URLS": base},
                                    stdout=log, stderr=log)
            try:
                alpha, beta, public = (Browser(base) for _ in range(3))
                for _ in range(80):
                    try:
                        if public.call("/healthz")["status"] == "ok":
                            break
                    except (OSError, urllib.error.URLError):
                        assert proc.poll() is None
                        time.sleep(.15)
                else:
                    raise RuntimeError("server readiness timed out")
                alpha.login("alpha@fixture.test")
                with closing(sqlite3.connect(db)) as c, c:
                    assert not c.execute("SELECT 1 FROM failure_events WHERE id='retention-startup'").fetchall()
                    c.execute("""INSERT INTO failure_events(id,t,occurred_at,level,category,event_name,trace_id,route_pattern,status_code)
                                 VALUES('retention-query','alpha',1,'warning','test','expired','fixture','/test',400)""")
                assert alpha.call("/api/t/alpha/audit/failures?category=test")["items"] == []
                beta.login("beta@fixture.test")
                alpha.call("/api/t/alpha/invite?probe="+MARKER,"POST",{"email":MARKER+"@fixture.test"},400,False)
                rows = alpha.call("/api/t/alpha/audit/failures?page=1&pageSize=1&category=validation")["items"]
                assert len(rows)==1 and rows[0]["event"]=="request.invalid" and rows[0]["status"]==400, rows
                assert rows[0]["path"].endswith("/{tenant}/invite"), rows
                assert not beta.call("/api/t/beta/audit/failures?category=validation")["items"]
                beta.call("/api/t/alpha/audit/failures",status=404)
                public.csrf = public.call("/api/csrf")["token"]
                public.call("/api/login?probe="+MARKER,"POST",{"email":"not-found@fixture.test","password":MARKER},401)
                root_rows = alpha.call("/api/platform/audit/failures?category=authentication")["items"]
                assert any(item["event"]=="request.unauthenticated" for item in root_rows), root_rows
                beta.call("/api/platform/audit/failures",status=403)
                for _ in range(80):
                    if any(d.get("id")==rows[0]["id"] for _, d in indexed):
                        break
                    time.sleep(.1)
                else:
                    raise RuntimeError("NEST fixture did not receive the persisted failure envelope")
                assert all(MARKER not in json.dumps(d) for _, d in indexed), indexed
                assert any(path.startswith("/consolekit-failures/_doc/") for path,_ in indexed)
                with closing(sqlite3.connect(db)) as conn, conn:
                    row=conn.execute("SELECT t,event_name,route_pattern FROM failure_events WHERE id=?",(rows[0]["id"],)).fetchone()
                    assert row and row[0]=="alpha" and MARKER not in str(row)
                print("PASS: SqlSugar failure query/write, MFA tenant/platform isolation, sanitized Serilog JSON, real NEST indexing to loopback fixture.")
            except BaseException:
                log.seek(0)
                print(log.read()[-8000:])
                raise
            finally:
                proc.terminate()
                try:
                    proc.wait(timeout=8)
                except subprocess.TimeoutExpired:
                    proc.kill()
                    proc.wait()
            log.seek(0)
            assert MARKER not in log.read()
    finally:
        search.shutdown()
