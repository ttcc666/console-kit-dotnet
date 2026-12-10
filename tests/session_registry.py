# 核对服务端会话列表与撤销结果，以及浏览器后续请求的认证状态。
"""HTTP integration smoke tests for individually revocable, MFA-preserving sessions."""
from test_appsettings import run_app, start_app
import base64
from contextlib import closing
import copy
import hmac
import http.cookiejar
import json
import os
import pathlib
import socket
import sqlite3
import struct
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[1]
DOTNET = os.getenv("DOTNET", "dotnet")
DLL = ROOT / "Server/bin/Debug/net10.0/Server.dll"
PW = "Session-test-9e!P"


class Browser:
    def __init__(self, base, agent="TestBrowser"):
        """为单个测试浏览器创建独立的 Cookie 会话，并初始化请求所需的 CSRF 状态。

        Args:
            base: 测试服务的基础 URL。
            agent: 会话请求使用的 User-Agent 值。
        """
        self.base = base
        self.agent = agent
        self.jar = http.cookiejar.CookieJar()
        self.client = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.jar))
        self.token = ""

    def clone(self):
        """逐个复制当前浏览器的 Cookie，保留用户代理和 CSRF 令牌以模拟同一会话。

        Returns:
            具有独立 Cookie 容器的浏览器副本。
        """
        clone = Browser(self.base, self.agent)
        for cookie in self.jar:
            clone.jar.set_cookie(copy.copy(cookie))
        clone.token = self.token
        return clone

    def req(self, path, method="GET", body=None, expected=200, csrf=True):
        """发送带用户代理的会话测试请求，并核对 HTTP 状态。

        Args:
            path: 相对于测试服务根地址的请求路径。
            method: 请求使用的 HTTP 方法。
            body: 请求正文；省略时不发送业务数据。
            expected: 预期的 HTTP 状态码。
            csrf: 是否随请求发送当前会话的 CSRF 令牌。

        Returns:
            非空 JSON 正文解析后的值；其他响应返回 None。

        Raises:
            AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
        """
        headers = {"User-Agent": self.agent}
        if csrf and method != "GET":
            headers["X-CSRF-TOKEN"] = self.token
        data = None if body is None else json.dumps(body).encode()
        if data is not None:
            headers["Content-Type"] = "application/json"
        req = urllib.request.Request(self.base + path, headers=headers, method=method, data=data)
        try:
            result = self.client.open(req, timeout=8)
        except urllib.error.HTTPError as exc:
            result = exc
        with result:
            payload = result.read()
            assert result.status == expected, (path, result.status, expected, payload)
            if payload and "application/json" in result.headers.get("Content-Type", ""):
                return json.loads(payload)

    def csrf(self):
        """从 /api/csrf 重新获取令牌并更新客户端缓存。"""
        self.token = self.req("/api/csrf")["token"]

    def login(self, email):
        """使用测试密码登录指定邮箱，并刷新登录后的 CSRF 令牌。

        Args:
            email: 参与测试的账号邮箱。
        """
        self.csrf()
        self.req("/api/login", "POST", {"email": email, "password": PW}, 204)
        self.csrf()

    def enroll(self):
        """注册并确认当前会话的 TOTP 验证器，刷新写请求令牌。

        Returns:
            注册确认接口返回的恢复码。
        """
        data = self.req("/api/security/enroll/start", "POST", {"password": PW})
        secret = data["secret"]
        key = base64.b32decode(secret + "=" * ((8 - len(secret) % 8) % 8))
        raw = hmac.digest(key, struct.pack(">Q", int(time.time()) // 30), "sha1")
        offset = raw[-1] & 15
        code = (int.from_bytes(raw[offset:offset + 4], "big") & 0x7fffffff) % 1_000_000
        response = self.req("/api/security/enroll/confirm", "POST", {"code": f"{code:06d}"})
        self.csrf()
        return response["recoveryCodes"]

    def verify(self, code):
        """提交二次验证码，确认返回 204 后刷新 CSRF 令牌。

        Args:
            code: 提交给二次验证接口的验证码或恢复码。
        """
        self.req("/api/security/verify", "POST", {"code": code}, 204)
        self.csrf()

    def sessions(self):
        """读取当前账号安全会话接口的 items 字段。

        Returns:
            服务端返回的会话记录列表。
        """
        return self.req("/api/security/sessions")["items"]


with tempfile.TemporaryDirectory() as folder:
    temp = pathlib.Path(folder)
    db = temp / "sessions.sqlite3"
    env = { "ASPNETCORE_ENVIRONMENT": "Development", "Console__Db": str(db),
           "Console__KeyDirectory": str(temp / "keys"), "Console__JobsEnabled": "false"}
    env.pop("ConnectionStrings__Postgres", None)
    for tenant, email in [("alpha", "one@example.test"), ("beta", "two@example.test")]:
        run_app([DOTNET, str(DLL), "bootstrap", tenant, tenant, email],
                       cwd=ROOT / "Server", env=env, input=PW+"\n", text=True, check=True)
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        base = f"http://127.0.0.1:{sock.getsockname()[1]}"
    with open(temp / "server.log", "w+") as log:
        process = start_app([DOTNET, str(DLL)], cwd=ROOT / "Server",
                                   env={**env, "ASPNETCORE_URLS": base}, stdout=log, stderr=log)
        try:
            a = Browser(base, "Mozilla/5.0 (Windows NT 10.0) Chrome/122.0 Raw-Private-Marker")
            for _ in range(80):
                try:
                    if a.req("/healthz")["status"] == "ok":
                        break
                except (OSError, AssertionError, urllib.error.URLError):
                    if process.poll() is not None:
                        raise RuntimeError("server stopped")
                    time.sleep(.1)
            else:
                raise RuntimeError("server startup exceeded timeout")
            a.login("one@example.test")
            a.req("/api/security/sessions", expected=428)
            with closing(sqlite3.connect(db)) as c, c:
                initial = c.execute("SELECT id,expires_at FROM auth_sessions").fetchone()
                assert initial
            recovery = a.enroll()
            first = a.sessions()
            assert len(first) == 1 and first[0]["current"] and first[0]["id"] == initial[0]
            assert first[0]["client"] == "Chrome · Windows"
            assert "Raw-Private-Marker" not in json.dumps(first)
            with closing(sqlite3.connect(db)) as c, c:
                assert c.execute("SELECT id,expires_at FROM auth_sessions").fetchone() == initial
            b = Browser(base, "Mozilla/5.0 (Linux) Firefox/123.0")
            b.login("one@example.test")
            with closing(sqlite3.connect(db)) as c, c:
                before = c.execute("SELECT id,expires_at FROM auth_sessions ORDER BY id").fetchall()
            b.verify(recovery[0])
            with closing(sqlite3.connect(db)) as c, c:
                assert c.execute("SELECT id,expires_at FROM auth_sessions ORDER BY id").fetchall() == before
            second = b.sessions()
            assert len(second) == 2 and second[0]["current"] and second[0]["client"] == "Firefox · Linux"
            other = Browser(base)
            other.login("two@example.test")
            other.enroll()
            other.req("/api/security/sessions/" + second[0]["id"], "DELETE", expected=404)
            a.req("/api/security/sessions/" + second[0]["id"], "DELETE", expected=400, csrf=False)
            copied_b = b.clone()
            a.req("/api/security/sessions/" + second[0]["id"], "DELETE", expected=204)
            copied_b.req("/api/me", expected=401)
            assert len(a.sessions()) == 1 and a.sessions()[0]["current"]
            c = Browser(base)
            c.login("one@example.test")
            c.verify(recovery[1])
            with closing(sqlite3.connect(db)) as db_conn, db_conn:
                db_conn.execute("UPDATE auth_sessions SET expires_at=? WHERE id=?",(int(time.time())-1,c.sessions()[0]["id"]))
            c.req("/api/me", expected=401)
            copied_a = a.clone()
            a.req("/api/security/sessions/" + initial[0], "DELETE", expected=204)
            copied_a.req("/api/me", expected=401)
            a.req("/api/me", expected=401)
            assert len(other.sessions()) == 1
            print("PASS: MFA pending/renewal, stable session/expiry, privacy, tenant/account isolation, CSRF, single revocation, current logout, expiry.")
        except BaseException:
            log.seek(0)
            print(log.read()[-8500:], file=sys.stderr)
            raise
        finally:
            process.terminate()
            try:
                process.wait(timeout=8)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
