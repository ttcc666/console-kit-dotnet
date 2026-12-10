# 验证配置版本的基线、回滚冲突、分页和审计脱敏。
"""Configuration history, legacy baseline, access and rollback HTTP regression."""
from test_appsettings import run_app, start_app
import base64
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
from contextlib import closing

ROOT = pathlib.Path(__file__).resolve().parents[1]
DOTNET = os.getenv("DOTNET", "dotnet")
DLL = ROOT / "Server/bin/Debug/net10.0/Server.dll"
PW = "Local-config-history-test-only!917"


class Browser:
    def __init__(self, base):
        """为单个测试浏览器创建独立的 Cookie 会话，并初始化请求所需的 CSRF 状态。

        Args:
            base: 测试服务的基础 URL。
        """
        self.base = base
        self.client = urllib.request.build_opener(
            urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar())
        )
        self.csrf = None

    def req(self, path, method="GET", payload=None, expect=200):
        """发送配置历史接口请求并核对状态码，依据响应类型读取正文。

        Args:
            path: 相对于测试服务根地址的请求路径。
            method: 请求使用的 HTTP 方法。
            payload: 要发送的请求正文。
            expect: 预期的 HTTP 响应码。

        Returns:
            解析后的 JSON 或原始响应字节。

        Raises:
            AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
        """
        headers = {}
        if method != "GET" and self.csrf:
            headers["X-CSRF-TOKEN"] = self.csrf
        if payload is not None:
            headers["Content-Type"] = "application/json"
        request = urllib.request.Request(self.base + path, method=method, headers=headers,
                                         data=None if payload is None else json.dumps(payload).encode())
        try:
            response = self.client.open(request, timeout=10)
        except urllib.error.HTTPError as e:
            response = e
        with response:
            raw = response.read()
            assert response.status == expect, (path, response.status, raw)
            return json.loads(raw) if raw and "application/json" in response.headers.get("Content-Type", "") else raw

    def refresh(self):
        """从 /api/csrf 读取当前会话令牌，供后续写请求使用。"""
        self.csrf = self.req("/api/csrf")["token"]

    def login_owner(self, email):
        """使用所有者账号登录，完成验证器注册后刷新 CSRF 令牌。

        Args:
            email: 参与测试的账号邮箱。
        """
        self.refresh()
        self.req("/api/login", "POST", {"email": email, "password": PW}, expect=204)
        self.refresh()
        setup = self.req("/api/security/enroll/start", "POST", {"password": PW})
        s = setup["secret"]
        key = base64.b32decode(s + "=" * (-len(s) % 8))
        mac = hmac.digest(key, struct.pack(">Q", int(time.time()) // 30), "sha1")
        i = mac[-1] & 15
        code = str((int.from_bytes(mac[i:i+4], "big") & 0x7fffffff) % 1_000_000).zfill(6)
        self.req("/api/security/enroll/confirm", "POST", {"code": code})
        self.refresh()


def main():
    """启动隔离的配置历史测试实例，核对版本、变更历史和回滚行为。"""
    with tempfile.TemporaryDirectory() as temp:
        temp = pathlib.Path(temp)
        db = temp / "history.sqlite3"
        env = { "ASPNETCORE_ENVIRONMENT": "Development", "Console__JobsEnabled": "false",
               "Console__Db": str(db), "Console__KeyDirectory": str(temp / "keys")}
        env.pop("ConnectionStrings__Postgres", None)
        for name in ("alpha", "beta"):
            run_app([DOTNET, str(DLL), "bootstrap", name, name, f"{name}@example.test"],
                           cwd=ROOT / "Server", env=env, input=PW+"\n", text=True, check=True)
        legacy = "912345678901234567"
        with closing(sqlite3.connect(db)) as c, c:
            c.execute("INSERT INTO config_entries(t,id,name,value) VALUES(?,?,?,?)",
                      ("alpha", legacy, "legacy", "before-upgrade"))
        with socket.socket() as s:
            s.bind(("127.0.0.1", 0))
            base = "http://127.0.0.1:" + str(s.getsockname()[1])
        with open(temp / "server.log", "w+") as log, start_app(
            [DOTNET, str(DLL)], cwd=ROOT / "Server", env={**env, "ASPNETCORE_URLS": base}, stdout=log, stderr=log
        ) as proc:
            try:
                for _ in range(70):
                    try:
                        if Browser(base).req("/healthz")["status"] == "ok":
                            break
                    except (OSError, AssertionError):
                        time.sleep(.1)
                else:
                    raise AssertionError("Server did not start")
                a, b, r = Browser(base), Browser(base), Browser(base)
                a.login_owner("alpha@example.test")
                b.login_owner("beta@example.test")
                p = "/api/t/alpha"
                history = p + f"/config/{legacy}/history"
                save = p + f"/config/{legacy}"
                first = a.req(history)
                assert first["currentVersion"] == 1 and first["items"][0]["action"] == "baseline"
                assert first["items"][0]["value"] == "before-upgrade" and first["items"][0]["at"] is None
                a.req(save, "PUT", {"name": "legacy-new", "value": "after-upgrade", "editVersion": 0})
                # Unchanged writes do not invent new history versions.
                a.req(save, "PUT", {"name": "legacy-new", "value": "after-upgrade", "editVersion": 1})
                second = a.req(history)
                assert second["currentVersion"] == 2
                assert [i["version"] for i in second["items"]] == [2, 1]
                b.req(history.replace("/alpha/", "/beta/"), expect=404)
                b.req(history + "/1/rollback", "POST", {"expectedVersion": 2}, expect=404)
                role = a.req(p+"/roles", "POST", {"name":"viewer", "grants":["config:read"]})["id"]
                token = a.req(p+"/invite", "POST", {"email":"reader@example.test"})["path"].split("=",1)[1]
                r.refresh()
                r.req("/api/invite/accept", "POST", {"token": token, "password": PW})
                r.refresh()
                reader = next(x for x in a.req(p+"/members")["items"] if x["name"]=="reader@example.test")
                member=p+"/members/"+reader["id"]
                revision=reader["editVersion"]
                a.req(member,"PUT",{"active":False,"roleIds":[role],"editVersion":revision})
                a.req(member,"PUT",{"roleIds":[role],"editVersion":revision+1})
                a.req(member,"PUT",{"active":"true","roleIds":[role],"editVersion":revision+2},expect=400)
                unchanged=next(x for x in a.req(p+"/members")["items"] if x["id"]==reader["id"])
                assert unchanged["active"] is False and unchanged["editVersion"]==revision+2
                a.req(member,"PUT",{"active":True,"roleIds":[role],"editVersion":revision+2})
                assert r.req(history)["currentVersion"] == 2
                r.req(history + "/1/rollback", "POST", {"expectedVersion": 2}, expect=403)
                a.req(history + "/1/rollback", "POST", {"expectedVersion": 1}, expect=412)
                assert a.req(history + "/1/rollback", "POST", {"expectedVersion": 2})["version"] == 3
                assert a.req(save,"PUT",{"name":"legacy","value":"stale","editVersion":2},expect=412)["code"]=="version_conflict"
                assert a.req(save,"PUT",{"name":"legacy","value":"invalid","editVersion":"3"},expect=400)["code"]=="validation_failed"
                item = a.req(history)["items"][0]
                assert item["action"] == "rollback" and item["sourceVersion"] == 1
                assert item["key"] == "legacy" and item["value"] == "before-upgrade"
                assert item["actor"] == "alpha@example.test"
                audits = a.req(p + "/audit/events?action=config.rollback")["items"]
                assert len(audits) == 1 and "before-upgrade" not in json.dumps(audits)
                a.req(p + "/config", "POST", {"name": "api.token", "value": "not-allowed"}, expect=400)
                a.req(p + "/config", "POST", {"name": "ui_color", "value": "blue"})
                assert [r["name"] for r in a.req(p + "/config?q=UI_")["items"]] == ["ui_color"]
                assert [r["name"] for r in a.req(p + "/config?q=EGAC")["items"]] == ["legacy"]
                assert not a.req(p + "/config?q=%25")["items"]
                # Config pagination returns the current version even when displaying older versions.
                for i in range(20):
                    a.req(save, "PUT", {"name": "legacy", "value": f"edit-{i}", "editVersion":3+i})
                assert a.req(history)["hasNext"]
                old_page = a.req(history + "?page=2")
                assert old_page["currentVersion"] == 23
                assert [i["version"] for i in old_page["items"]] == [3, 2, 1]
                print("PASS: configuration history, legacy baseline, permissions/isolation, rollback conflict, redacted audit, pagination")
            except BaseException:
                log.seek(0)
                print(log.read()[-7500:])
                raise
            finally:
                proc.terminate()
                try:
                    proc.wait(timeout=8)
                except subprocess.TimeoutExpired:
                    proc.kill()
                    proc.wait()


if __name__ == "__main__":
    main()
