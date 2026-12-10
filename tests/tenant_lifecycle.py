# 覆盖邀请开户、配额、到期、归档与恢复等租户生命周期操作。
"""Loopback test of invite-first onboarding, quotas, expiry and archival."""
import base64
import hmac
import json
import pathlib
import shutil
import socket
import struct
import subprocess
import tempfile
import time
import urllib.error

from invites import APP, DOTNET, PASSWORD, ROOT, Browser, token_of


def mfa(browser):
    """为当前生命周期测试会话注册 TOTP，提交验证码后更新 CSRF 令牌。

    Args:
        browser: 已建立 Cookie 会话的测试客户端。
    """
    key = browser.send("/api/security/enroll/start", "POST", {"password": PASSWORD})["secret"]
    raw = base64.b32decode(key + "=" * ((8 - len(key) % 8) % 8))
    mac = hmac.digest(raw, struct.pack(">Q", int(time.time()) // 30), "sha1")
    offset = mac[-1] & 15
    code = str((int.from_bytes(mac[offset:offset + 4], "big") & 0x7FFFFFFF) % 1000000).zfill(6)
    browser.send("/api/security/enroll/confirm", "POST", {"code": code})
    browser.refresh()


def verify(base):
    """通过平台和普通账号核对租户邀请入驻、成员配额、过期、归档与恢复。

    Args:
        base: 测试服务的基础 URL。
    """
    platform, stranger = Browser(base), Browser(base)
    platform.owner_session("platform@example.test")
    stranger.owner_session("stranger@example.test")
    p = "/api/platform/tenants"
    managed, tenant = p + "/newtenant", "/api/t/newtenant"
    data = {"slug": "newtenant", "name": "入驻新租户", "ownerEmail": "future@example.test",
            "plan": "trial", "maxMembers": 2}
    stranger.send(p + "/onboarding", "POST", data, 403)
    created = platform.send(p + "/onboarding", "POST", data, 201)
    assert created["state"] == "invited" and created["lifecycleId"].isdigit()
    old = token_of(created)
    recipient = Browser(base); recipient.refresh()
    recipient.send("/api/tenant-onboarding/complete", "POST", {"token": old}, 401)
    details = platform.send(managed + "/lifecycle")
    assert details["state"] == "invited" and details["memberCount"] == 0
    platform.send(managed, "PUT", {"name": "绕过", "active": True}, 409)
    platform.send(p + "/onboarding", "POST", data, 409)

    token = token_of(platform.send(managed + "/onboarding/reissue", "POST"))
    assert token != old
    recipient.send("/api/tenant-onboarding/claim", "POST", {"token": old, "password": PASSWORD}, 400)
    stranger.send("/api/tenant-onboarding/claim", "POST", {"token": token, "password": PASSWORD}, 400)
    result = recipient.send("/api/tenant-onboarding/claim", "POST", {"token": token, "password": PASSWORD})
    assert result["state"] == "claimed" and result["mfaRequired"]
    recipient.refresh()
    assert recipient.send("/api/me")["tenants"] == []
    recipient.send(tenant + "/context", expected=404)
    recipient.send("/api/tenant-onboarding/complete", "POST", {"token": token}, 428)
    mfa(recipient)
    recipient.send("/api/tenant-onboarding/complete", "POST", {"token": token})
    recipient.send("/api/tenant-onboarding/complete", "POST", {"token": token}, 400)
    assert recipient.send(tenant + "/context")["owner"]
    assert recipient.send(tenant + "/org-tree")["items"]
    assert len(recipient.send(tenant + "/roles")["items"]) >= 2
    assert platform.send(managed + "/lifecycle")["memberCount"] == 1

    pending = token_of(recipient.send(tenant + "/invite", "POST", {"email": "pending@example.test"}))
    platform.send(managed + "/plan", "PUT", {"plan": "trial", "maxMembers": 1, "expiresAt": None})
    recipient.send(tenant + "/invite", "POST", {"email": "overcap@example.test"}, 409)
    guest = Browser(base); guest.refresh()
    rejection = guest.send("/api/invite/accept", "POST", {"token": pending, "password": PASSWORD}, 409)
    assert rejection["code"] == "tenant_member_capacity"
    platform.send(managed + "/plan", "PUT", {"plan": "trial", "maxMembers": 2, "expiresAt": int(time.time()) - 1})
    assert platform.send(managed + "/lifecycle")["state"] == "expired"
    recipient.send(tenant + "/context", expected=404)
    assert recipient.send("/api/me")["tenants"] == []
    platform.send(managed + "/plan", "PUT", {"plan": "standard", "maxMembers": None, "expiresAt": None})
    assert recipient.send(tenant + "/context")["owner"]

    recipient.send(tenant + "/config", "POST", {"name": "sample", "value": "private-value-should-not-export"})
    stranger.send(managed + "/export", expected=403)
    export = platform.send(managed + "/export")
    serialized = json.dumps(export)
    assert export["tenant"]["tenant"] == "newtenant" and "sample" in export["configurationKeys"]
    assert "private-value-should-not-export" not in serialized and "future@example.test" not in serialized
    assert token not in serialized and "password" not in serialized.lower()
    platform.send(managed + "/archive", "POST", {"confirmation": "wrong"}, 400)
    platform.send(managed + "/archive", "POST", {"confirmation": "newtenant"}, 204)
    assert platform.send(managed + "/lifecycle")["state"] == "archived"
    recipient.send(tenant + "/context", expected=404)
    platform.send(managed, "PUT", {"name": "绕过", "active": True}, 409)
    platform.send(managed + "/restore", "POST", {"confirmation": "newtenant"}, 204)
    assert recipient.send(tenant + "/context")["owner"]
    guest.send("/api/invite/accept", "POST", {"token": pending, "password": PASSWORD}, 400)
    assert platform.send(managed + "/lifecycle")["state"] == "active"
    print("PASS: invitation-first MFA completion, quota/expiry, archive/restore, redacted tenant export")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as directory:
        work = pathlib.Path(directory)
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            base = "http://127.0.0.1:" + str(listener.getsockname()[1])
        shutil.copyfile(ROOT / "appsettings.json", work / "appsettings.json")
        (work / "wwwroot").mkdir()
        (work / "appsettings.Local.json").write_text(json.dumps({
            "Hosting": {"Environment": "Development"},
            "Kestrel": {"Endpoints": {"Http": {"Url": base}}},
            "Console": {"Db": str(work / "data.sqlite3"), "KeyDirectory": str(work / "keys"), "JobsEnabled": False}
        }), encoding="utf-8")
        for slug in ("platform", "stranger"):
            subprocess.run([DOTNET, str(APP), "bootstrap", slug, slug, f"{slug}@example.test"],
                           cwd=work, input=PASSWORD + "\n", text=True, check=True)
        subprocess.run([DOTNET, str(APP), "platform-admin", "platform@example.test"], cwd=work, check=True)
        with open(work / "log", "w+") as log, subprocess.Popen([DOTNET, str(APP)], cwd=work,
                stdout=log, stderr=log) as server:
            try:
                for _ in range(100):
                    try:
                        if Browser(base).send("/healthz")["status"] == "ok":
                            break
                    except (OSError, AssertionError, urllib.error.URLError):
                        time.sleep(.1)
                else:
                    raise RuntimeError("server failed to start")
                verify(base)
            except BaseException:
                log.seek(0); print(log.read()[-6000:])
                raise
            finally:
                server.terminate()
                try:
                    server.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    server.kill(); server.wait()
