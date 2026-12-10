# 模拟浏览器账号接受、撤销和重发邀请，检查凭据的有效范围。
"""HTTP regression checks for invitations; uses throwaway SQLite and loopback only."""
from contextlib import closing
from test_appsettings import run_app, start_app
import base64
import concurrent.futures
import hashlib
import hmac
import http.cookiejar
import json
import os
import pathlib
import re
import socket
import sqlite3
import struct
import subprocess
import tempfile
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[1] / "Server"
DOTNET = os.getenv("DOTNET", "dotnet")
APP = ROOT / "bin/Debug/net10.0/Server.dll"
PASSWORD = "Test-Invite-Pass-407"


class Browser:
    def __init__(self, root):
        """为单个测试浏览器创建独立的 Cookie 会话，并初始化请求所需的 CSRF 状态。

        Args:
            root: 测试服务的基础 URL。
        """
        self.root = root
        self.client = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        self.csrf = ""

    def send(self, path, verb="GET", data=None, expected=200, *, read_revision=True):
        """发送附带 CSRF 的请求；编辑受版本控制的资源时可先查询当前版本。

        Args:
            path: 相对于测试服务根地址的请求路径。
            verb: 请求使用的 HTTP 方法。
            data: 要发送的请求体。
            expected: 允许的单个 HTTP 状态码或状态码元组。
            read_revision: 是否在更新特定资源前读取当前 editVersion。

        Returns:
            预期为单个状态时返回 JSON 或 None；预期为元组时返回实际状态及正文值。

        Raises:
            AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
        """
        edit=re.fullmatch(r"(/api/t/[^/]+/(?:members|roles|departments|config|dictionary|jobs))/([^/]+)",path)
        if read_revision and verb=="PUT" and edit and isinstance(data,dict) and "editVersion" not in data:
            status, listing=self.send(edit[1]+"?pageSize=100",expected=(200,403,404))
            if status==200:
                item=next((item for item in listing["items"] if item["id"]==edit[2]),None)
                if item is not None:
                    data={**data,"editVersion":item["editVersion"]}
        headers = {"X-CSRF-TOKEN": self.csrf}
        if data is not None:
            headers["Content-Type"] = "application/json"
        req = urllib.request.Request(self.root + path, method=verb, headers=headers,
                                     data=json.dumps(data).encode() if data is not None else None)
        try:
            res = self.client.open(req, timeout=10)
        except urllib.error.HTTPError as error:
            res = error
        try:
            body = res.read()
            allowed = expected if isinstance(expected, tuple) else (expected,)
            assert res.status in allowed, (verb, path, allowed, res.status, body)
            return (res.status, json.loads(body) if body else None) if isinstance(expected, tuple) else json.loads(body) if body else None
        finally:
            res.close()

    def refresh(self):
        """从 /api/csrf 读取当前会话令牌，供后续写请求使用。"""
        self.csrf = self.send("/api/csrf")["token"]

    def owner_session(self, email):
        """为测试所有者建立会话，注册并确认 TOTP，然后刷新 CSRF 令牌。

        Args:
            email: 参与测试的账号邮箱。
        """
        self.refresh()
        self.send("/api/login", "POST", {"email": email, "password": PASSWORD}, 204)
        self.refresh()
        secret = self.send("/api/security/enroll/start", "POST", {"password": PASSWORD})["secret"]
        key = base64.b32decode(secret + "=" * ((8 - len(secret) % 8) % 8))
        mac = hmac.digest(key, struct.pack(">Q", int(time.time()) // 30), "sha1")
        off = mac[-1] & 15
        code = str((int.from_bytes(mac[off:off + 4], "big") & 0x7FFFFFFF) % 1000000).zfill(6)
        self.send("/api/security/enroll/confirm", "POST", {"code": code})
        self.refresh()


def token_of(item):
    """从邀请条目的 path 字段提取首个等号后的令牌。

    Args:
        item: 包含邀请链接 path 的响应条目。

    Returns:
        用于完成邀请流程的令牌文本。
    """
    return item["path"].split("=", 1)[1]


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as d:
        work = pathlib.Path(d)
        env = { "ASPNETCORE_ENVIRONMENT": "Development",
               "Console__Db": str(work / "db.sqlite3"), "Console__KeyDirectory": str(work / "keys"),
               "Console__JobsEnabled": "false"}
        env.pop("ConnectionStrings__Postgres", None)
        for slug in ("alpha", "beta"):
            run_app([DOTNET, str(APP), "bootstrap", slug, slug, slug + "@example.test"],
                           cwd=ROOT, env=env, input=PASSWORD + "\n", text=True, check=True)
        # Simulate the previous release: a valid live token without an invitation-history row.
        legacy = "FA" * 32
        digest = hashlib.sha256(legacy.encode()).hexdigest().upper()
        with closing(sqlite3.connect(work / "db.sqlite3")) as c, c:
            c.execute("INSERT INTO tokens(digest,kind,t,email,expires) VALUES(?,'invite','alpha',?,?)",
                      (digest, "legacy@example.test", int(time.time()) + 600))

        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            url = "http://127.0.0.1:" + str(sock.getsockname()[1])
        with open(work / "log", "w+") as log, start_app([DOTNET, str(APP)], cwd=ROOT,
                env={**env, "ASPNETCORE_URLS": url}, stdout=log, stderr=log) as server:
            try:
                for _ in range(80):
                    try:
                        if Browser(url).send("/healthz")["status"] == "ok":
                            break
                    except (OSError, AssertionError, urllib.error.URLError):
                        time.sleep(.1)
                else:
                    raise RuntimeError("server failed to start")

                a, b = Browser(url), Browser(url)
                a.owner_session("alpha@example.test")
                b.owner_session("beta@example.test")
                invite = "/api/t/alpha/invite"
                history = "/api/t/alpha/invitations"
                accept = "/api/invite/accept"
                assert a.send(history)["items"] == [], "orphan tokens are not backfilled"
                b.send(history, expected=404)
                a.send(invite, "POST", {"email": "revocation@example.test"})
                item = a.send(history)["items"][0]
                assert item["status"] == "pending" and "digest" not in item
                b.send("/api/t/beta/invitations/" + item["id"], "DELETE", expected=404)
                a.send(history + "/" + item["id"], "DELETE", expected=204)
                a.send(history + "/" + item["id"], "DELETE", expected=204)
                visitor = Browser(url); visitor.refresh()
                visitor.send(accept, "POST", {"token": legacy, "password": PASSWORD}, 400)

                old = token_of(a.send(invite, "POST", {"email": "new@example.test"}))
                new = token_of(a.send(invite, "POST", {"email": "new@example.test"}))
                visitor.send(accept, "POST", {"token": old, "password": PASSWORD}, 400)
                visitor.send(accept, "POST", {"token": new, "password": PASSWORD})
                visitor.refresh()
                visitor.send(history, expected=403)
                new_rows = [r for r in a.send(history)["items"] if r["email"] == "new@example.test"]
                assert {r["status"] for r in new_rows} == {"revoked", "accepted"}
                accepted = next(r for r in new_rows if r["status"] == "accepted")
                a.send(history + "/" + accepted["id"], "DELETE", expected=409)
                a.send(invite, "POST", {"email": "expired@example.test"})
                with closing(sqlite3.connect(work / "db.sqlite3")) as c, c:
                    c.execute("UPDATE invitations SET expires=0 WHERE t='alpha' AND email='expired@example.test'")
                expired = next(r for r in a.send(history)["items"] if r["email"] == "expired@example.test")
                assert expired["status"] == "expired"
                a.send(history + "/" + expired["id"], "DELETE", expected=409)

                race = token_of(a.send(invite, "POST", {"email": "race@example.test"}))
                pending = next(r for r in a.send(history)["items"] if r["email"] == "race@example.test")
                runner = Browser(url); runner.refresh()
                with concurrent.futures.ThreadPoolExecutor(2) as pool:
                    use = pool.submit(runner.send, accept, "POST", {"token": race, "password": PASSWORD}, (200, 400))
                    revoke = pool.submit(a.send, history + "/" + pending["id"], "DELETE", None, (204, 409))
                    assert (use.result()[0], revoke.result()[0]) in {(200, 409), (400, 204)}
                assert any(r["name"] == "invite.revoke" for r in a.send("/api/t/alpha/audit/events")["items"])
                assert "digest" not in json.dumps(a.send(history))
                print("PASS: orphan token refused, expiry, revoke/accept serialization, supersession, audit and tenant isolation.")
            except BaseException:
                log.seek(0)
                print(log.read()[-6000:])
                raise
            finally:
                server.terminate()
                try:
                    server.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    server.kill()
                    server.wait()
