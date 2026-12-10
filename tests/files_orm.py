# 用两个租户验证文件下载、范围内用量和导入批次的隔离。
"""HTTP regression for typed file persistence, scoped aggregation and private local storage."""
import json
import os
import pathlib
import socket
import tempfile
import time
import urllib.error
import urllib.request
import uuid

from access_management import grant_role, invite
from content_transfer import get_file, parse_csv, upload
from invites import APP, DOTNET, PASSWORD, ROOT, Browser
from test_appsettings import run_app, start_app


def submit(browser, path, filename, content, expected=201):
    """构造文件表单并通过已有浏览器会话上传，核对预期状态。

    Args:
        browser: 已建立 Cookie 会话的测试客户端。
        path: 相对于测试服务根地址的请求路径。
        filename: 上传请求中声明的文件名。
        content: 上传文件的原始内容字节。
        expected: 预期的 HTTP 状态码。

    Returns:
        响应 JSON；空正文返回 None。

    Raises:
        AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
    """
    boundary = uuid.uuid4().hex
    body = (f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="{filename}"\r\n'
            'Content-Type: application/octet-stream\r\n\r\n').encode() + content + f'\r\n--{boundary}--\r\n'.encode()
    req = urllib.request.Request(browser.root + path, body, {
        "Content-Type": f"multipart/form-data; boundary={boundary}",
        "X-CSRF-TOKEN": browser.csrf,
    })
    try:
        res = browser.client.open(req, timeout=10)
    except urllib.error.HTTPError as error:
        res = error
    with res:
        raw = res.read()
        assert res.status == expected, (path, expected, res.status, raw)
        return json.loads(raw) if raw else None


def exercise(url, storage):
    """使用真实 HTTP 请求和测试存储目录核对文件操作、隔离及恢复行为。

    Args:
        url: 测试服务的基础 URL。
        storage: 实例使用的本地文件存储根目录。
    """
    a, b = Browser(url), Browser(url)
    a.owner_session("owner-alpha@example.test")
    b.owner_session("owner-beta@example.test")
    root = "/api/t/alpha"
    files = root + "/files"
    other = "/api/t/beta/files"
    assert a.send(files)["usageBytes"] == 0
    a.send(files + "/bad-id/download", expected=404)
    alpha_file = submit(a, files, "alpha.txt", b"alpha")["id"]
    beta_file = submit(b, other, "beta.txt", b"beta")["id"]
    b.send(files + "/" + alpha_file + "/download", expected=404)
    a.send(files + "/" + beta_file + "/download", expected=404)
    assert get_file(a, files + "/" + alpha_file + "/download") == b"alpha"
    assert (storage / "alpha" / alpha_file).read_bytes() == b"alpha"

    me = "files.actor@example.test"
    peer_email = "files.peer@example.test"
    actor, peer = invite(a, url, me), invite(a, url, peer_email)
    own = a.send(root + "/roles", "POST", {
        "name": "自己的文件", "grants": ["files:write"], "dataScope": "own"
    })["id"]
    dept_role = a.send(root + "/roles", "POST", {
        "name": "查看部门文件", "grants": ["files:read"], "dataScope": "department"
    })["id"]
    department = a.send(root + "/departments", "POST", {"name": "文件小组"})["id"]
    members = {row["name"]: row["id"] for row in a.send(root + "/members")["items"]}
    grant_role(a, "alpha", members[me], [own, dept_role], department)
    grant_role(a, "alpha", members[peer_email], [own], department)
    assert actor.send(files)["usageBytes"] == 0
    mine = submit(actor, files, "actor.txt", b"actor")["id"]
    theirs = submit(peer, files, "peer.txt", b"p")["id"]
    view = actor.send(files)
    assert view["usageBytes"] == 6 and view["usageIsScoped"] and view["canUpload"]
    assert {r["id"]: r["canDelete"] for r in view["items"]} == {mine: True, theirs: False}
    assert get_file(actor, files + "/" + theirs + "/download") == b"p"
    actor.send(files + "/" + theirs, "DELETE", expected=404)
    actor.send(files + "/" + alpha_file + "/download", expected=404)
    assert actor.send(files + "?page=2")["items"] == []
    assert a.send(files)["usageBytes"] == 11
    submit(actor, files, "quota.txt", b"too large", expected=413)

    grant_role(a, "alpha", members[me], [own], department)
    assert [r["id"] for r in actor.send(files)["items"]] == [mine]
    actor.send(files + "/" + theirs + "/download", expected=404)
    actor.send(files + "/" + mine, "DELETE", expected=204)
    assert not (storage / "alpha" / mine).exists()
    assert actor.send(files)["usageBytes"] == 0

    base_transfer = root + "/transfers"
    preview = base_transfer + "/dictionary/preview"
    export = base_transfer + "/dictionary/export/csv"
    source = b"Group,Key,Label,Active\r\nsettings,key,Original,true\r\n"
    batch = upload(a, preview, "dictionary.csv", source)
    assert batch["create"] == 1
    assert parse_csv(get_file(a, export)) == [["ConsoleKit CSV v2: Group", "Key", "Label", "Active"]]
    a.send(base_transfer + "/batches/" + batch["id"] + "/commit", "POST")
    updated = source.replace(b"Original", b"Updated")
    batch = upload(a, preview + "?replace=true", "dictionary.csv", updated)
    assert batch["update"] == 1
    a.send(base_transfer + "/batches/" + batch["id"] + "/commit", "POST")
    assert parse_csv(get_file(a, export))[-1] == ["settings", "key", "Updated", "true"]
    b.send(export, expected=404)
    print("PASS: local file CRUD, scoped joins/usage, quotas, tenant isolation and transfer center")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as temp:
        work = pathlib.Path(temp)
        config = {"ASPNETCORE_ENVIRONMENT": "Development",
                  "Console__Db": str(work / "files.sqlite"), "Console__KeyDirectory": str(work / "keys"),
                  "Console__JobsEnabled": False,
                  "ConnectionStrings__Postgres": os.getenv("CONSOLEKIT_FILES_TEST_POSTGRES", ""),
                  "Files__Root": str(work / "assets"), "Files__MaxFileBytes": 16, "Files__QuotaBytes": 16}
        for tenant in ("alpha", "beta"):
            run_app([DOTNET, str(APP), "bootstrap", tenant, tenant, f"owner-{tenant}@example.test"],
                    cwd=ROOT, env=config, input=PASSWORD + "\n", text=True, check=True)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            base = f"http://127.0.0.1:{sock.getsockname()[1]}"
        with (work / "server.log").open("w+") as log, start_app([DOTNET, str(APP)], cwd=ROOT,
                env={**config, "ASPNETCORE_URLS": base}, stdout=log, stderr=log) as app:
            try:
                for _ in range(100):
                    try:
                        if Browser(base).send("/healthz")["status"] == "ok":
                            break
                    except (OSError, AssertionError):
                        time.sleep(.1)
                else:
                    raise AssertionError("server did not become ready")
                exercise(base, work / "assets")
            except BaseException:
                log.seek(0)
                print(log.read()[-12000:])
                raise
            finally:
                app.terminate()
