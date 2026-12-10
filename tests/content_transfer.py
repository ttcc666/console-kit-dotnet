# 从 HTTP 端口验证语言、模板及 CSV、XLSX 的预检、提交和往返结果。
"""HTTP regression for localization, template history, and durable allowlisted transfers."""
import csv
from contextlib import closing
import io
import json
import os
import pathlib
import socket
import sqlite3
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
import uuid
import zipfile

from invites import APP, DOTNET, PASSWORD, ROOT, Browser
from test_appsettings import run_app, start_app


def upload(browser, path, name, data, *, literal_quotes=False):
    """提交 multipart 文件供导入预览，可附带按字面处理引号的表单选项。

    Args:
        browser: 已建立 Cookie 会话的测试客户端。
        path: 相对于测试服务根地址的请求路径。
        name: 上传表单使用的文件名。
        data: 上传文件的原始字节。
        literal_quotes: 是否在表单中启用按字面处理引号的选项。

    Returns:
        服务端返回的预览 JSON。
    """
    boundary = uuid.uuid4().hex
    body = (f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="{name}"\r\n'
            'Content-Type: application/octet-stream\r\n\r\n').encode() + data + f'\r\n--{boundary}--\r\n'.encode()
    if literal_quotes:
        field = f'--{boundary}\r\nContent-Disposition: form-data; name="literalQuotes"\r\n\r\non\r\n'
        body = field.encode() + body
    req = urllib.request.Request(browser.root + path, body, {
        "Content-Type": "multipart/form-data; boundary=" + boundary,
        "X-CSRF-TOKEN": browser.csrf,
    })
    with browser.client.open(req, timeout=10) as reply:
        return json.load(reply)


def get_file(browser, path):
    """使用浏览器会话下载指定资源并读取完整正文。

    Args:
        browser: 已建立 Cookie 会话的测试客户端。
        path: 相对于测试服务根地址的请求路径。

    Returns:
        下载文件的原始字节。
    """
    with browser.client.open(browser.root + path, timeout=10) as reply:
        return reply.read()


def parse_csv(data):
    """按支持 BOM 的 UTF-8 编码解码 CSV 并逐行拆分字段。

    Args:
        data: CSV 文件的原始字节。

    Returns:
        由各行字段列表组成的列表。
    """
    return list(csv.reader(io.StringIO(data.decode("utf-8-sig"))))


def tests(base, database):
    """验证内容导入预览、提交与导出，通过 HTTP 结果和数据库状态核对数据转换。

    Args:
        base: 测试服务的基础 URL。
        database: 当前测试实例使用的数据库路径。
    """
    anon = Browser(base)
    assert anon.send("/api/localization?locale=en-US")["messages"]["nav.dashboard"] == "Dashboard"
    anon.send("/api/localization?locale=invalid", expected=400)
    anon.send("/api/profile/locale", expected=401)
    a, b = Browser(base), Browser(base)
    a.owner_session("owner-alpha@example.test")
    b.owner_session("owner-beta@example.test")
    a.send("/api/profile/locale", "PUT", {"locale": "en-US"})
    assert a.send("/api/profile/locale")["locale"] == "en-US"
    assert b.send("/api/profile/locale")["locale"] == "zh-CN"
    t = "/api/t/alpha"
    config = t + "/config"
    conf = a.send(config, "POST", {"name": "ui_color", "value": "blue"})["id"]
    a.send(config + "/" + conf, "PUT", {"name": "ui_color", "value": "red"})
    assert [r["id"] for r in a.send(config + "?q=UI_")["items"]] == [conf]
    assert [r["id"] for r in a.send(config + "?q=color")["items"]] == [conf]
    assert not a.send(config + "?q=%25")["items"]
    revisions = t + "/config/" + conf + "/history"
    assert a.send(revisions)["items"][0]["actor"] == "owner-alpha@example.test"
    assert a.send(revisions + "/1/rollback", "POST", {"expectedVersion": 2})["version"] == 3

    menu = t + "/menu-tree"
    parent = a.send(menu + "/new", "PUT", {"kind":"directory", "label":"Tools"})["id"]
    config_node = next(n["id"] for n in a.send(menu + "?manage=true")["items"] if n["routeKey"] == "config")
    leaf = a.send(menu + "/" + config_node, "PUT", {"kind":"menu", "label":"Preferences",
                 "parentId":parent, "routeKey":"config", "permission":"config:read"})
    moved = a.send(menu + "/" + leaf["id"], "PUT", {"kind":"menu", "label":"Preferences", "routeKey":"config"})
    assert moved["parentId"] is None and moved["permission"] is None
    stored = next(x for x in a.send(menu + "?manage=true")["items"] if x["id"] == leaf["id"])
    assert stored["parentId"] is None and stored["permission"] is None
    a.send(menu + "/" + parent, "DELETE", expected=204)
    ancestor = None
    for i in range(20):
        ancestor = a.send(menu + "/new", "PUT", {"kind": "directory", "label": str(i), "parentId": ancestor})["id"]
    subtree = a.send(menu + "/new", "PUT", {"kind": "directory", "label": "Subtree"})["id"]
    child = a.send(menu + "/new", "PUT", {"kind": "directory", "label": "Child", "parentId": subtree})["id"]
    a.send(menu + "/" + subtree, "PUT", {"kind": "directory", "label": "Subtree", "parentId": ancestor}, 400)
    a.send(menu + "/" + child, "PUT", {"kind": "directory", "label": "Child", "parentId": ancestor})


    overrides = t + "/localization/overrides"
    localized = {"locale": "en-US", "key": "nav.dashboard", "value": "My tenant view"}
    assert a.send(overrides, "PUT", localized)["id"].isdecimal()
    assert a.send(t + "/localization?locale=en-US")["messages"]["nav.dashboard"] == "My tenant view"
    assert anon.send("/api/localization?locale=en-US")["messages"]["nav.dashboard"] == "Dashboard"
    b.send(t + "/localization?locale=en-US", expected=404)
    assert b.send("/api/t/beta/localization?locale=en-US")["messages"]["nav.dashboard"] == "Dashboard"
    a.send(overrides, "PUT", {**localized, "key": "../config"}, 400)
    a.send(overrides, "PUT", {**localized, "key": "app.title\n"}, 400)

    template = {"key": "welcome", "name": "Welcome", "channel": "mail",
                "subject": "Hi {{name}}", "body": 'Welcome <script>literal</script> {{name}} {{team}}'}
    preview = a.send(t + "/templates/preview", "POST", {**template, "values": {"name": "Bob\nTester"}})
    assert preview["subject"] == "Hi Bob Tester" and preview["missing"] == ["team"]
    assert preview["contentType"] == "text/plain" and "<script>literal</script>" in preview["body"]
    a.send(t + "/templates/preview", "POST", {**template, "body": "{{bad name}}"}, 400)
    made = a.send(t + "/templates", "POST", template, 201)
    assert isinstance(made["id"], str) and made["id"].isdecimal() and made["version"] == 1
    path = t + "/templates/" + made["id"]
    a.send(path, "PUT", {**template, "body": "New {{name}}", "expectedVersion": 1})
    a.send(path, "PUT", {**template, "expectedVersion": 1}, 412)
    history = a.send(path + "/versions")
    assert [v["version"] for v in history["items"]] == [2, 1] and history["currentVersion"] == 2
    assert a.send(path + "/rollback", "POST", {"version": 1, "expectedVersion": 2})["version"] == 3
    assert a.send(path)["body"] == template["body"]
    b.send(path, expected=404)
    b.send("/api/t/beta/templates/" + made["id"], expected=404)

    transfer = t + "/transfers"
    limits = a.send(transfer)
    assert limits["maxRows"] == 1000
    rows = "".join(f"batch,key{i},Label,true\r\n" for i in range(1000))
    at_limit = ("Group,Key,Label,Active\r\n" + rows).encode()
    assert upload(a, transfer + "/dictionary/preview", "limit.csv", at_limit)["status"] == "ready"
    excess = upload(a, transfer + "/dictionary/preview", "excess.csv", at_limit + b"batch,overflow,Label,true\r\n")
    assert excess["status"] == "invalid" and "1000" in excess["errors"][0]["error"]
    providers = limits["providers"]
    assert {p["key"] for p in providers} == {"dictionary", "localization"}
    a.send(transfer + "/accounts/export/csv", expected=404)
    source = b"Group,Key,Label,Active\r\nnumbers,one,One,true\r\nnumbers,two,Two,0\r\n"
    ready = upload(a, transfer + "/dictionary/preview", "good.csv", source)
    assert ready["status"] == "ready" and ready["create"] == 2 and ready["errorCount"] == 0
    assert upload(a, transfer + "/dictionary/preview", "good.csv", source)["id"] == ready["id"]
    path = transfer + "/batches/" + ready["id"]
    assert not a.send(t + "/dictionary")["items"], "preview must not write rows"
    assert a.send(path)["status"] == "ready"
    b.send("/api/t/beta/transfers/batches/" + ready["id"], expected=404)
    assert a.send(path + "/commit", "POST")["status"] == "committed"
    assert a.send(path + "/commit", "POST")["status"] == "committed"
    a.send(path + "/cancel", "POST", expected=409)
    assert ["numbers", "two", "Two", "false"] in parse_csv(get_file(a, transfer + "/dictionary/export/csv"))
    workbook = get_file(a, transfer + "/dictionary/export/xlsx")
    with zipfile.ZipFile(io.BytesIO(workbook)) as package:
        assert any(name.startswith("xl/worksheets/") for name in package.namelist())
        with io.BytesIO() as modified:
            with zipfile.ZipFile(modified, "w") as replacement:
                for name in package.namelist():
                    content = package.read(name)
                    if name.startswith("xl/worksheets/") and name.endswith(".xml"):
                        content = content.replace(b"</c>", b"<f>1+1</f></c>", 1)
                    replacement.writestr(name, content)
            illegal_workbook = modified.getvalue()
    illegal = upload(a, transfer + "/dictionary/preview", "with-formula.xlsx", illegal_workbook)
    assert illegal["status"] == "invalid" and illegal["errorCount"] == 1
    roundtrip = upload(a, transfer + "/dictionary/preview?replace=true", "roundtrip.xlsx", workbook)
    assert roundtrip["status"] == "ready" and roundtrip["update"] == 2, roundtrip
    roundtrip_path = transfer + "/batches/" + roundtrip["id"]
    assert a.send(roundtrip_path + "/cancel", "POST")["status"] == "cancelled"
    assert a.send(roundtrip_path + "/cancel", "POST")["status"] == "cancelled"
    a.send(roundtrip_path + "/commit", "POST", expected=409)
    bad = upload(a, transfer + "/dictionary/preview", "bad.csv", b"Group,Key,Label,Active\r\nletters,?,X,yes\r\n")
    assert bad["status"] == "invalid" and bad["errors"][0]["row"] == 2
    assert parse_csv(get_file(a, transfer + "/batches/" + bad["id"] + "/errors.csv"))[1][0] == "2"
    invalid = upload(a, transfer + "/dictionary/preview", "junk.xlsx", b"not a workbook")
    assert invalid["status"] == "invalid" and invalid["errorCount"] == 1

    loc_source = "Locale,Key,Value\r\nen-US,nav.dashboard,=2+2\r\n".encode()
    loc_path = transfer + "/localization/preview?replace=true"
    stage = upload(a, loc_path, "labels.csv", loc_source)
    assert stage["status"] == "ready" and stage["update"] == 1
    a.send(overrides, "PUT", {**localized, "value": "Concurrent edit"})
    a.send(transfer + "/batches/" + stage["id"] + "/commit", "POST", expected=409)
    assert a.send(t + "/localization?locale=en-US")["messages"]["nav.dashboard"] == "Concurrent edit"
    fresh = upload(a, loc_path, "labels.csv", loc_source)
    assert fresh["id"] != stage["id"]
    assert a.send(transfer + "/batches/" + fresh["id"] + "/commit", "POST")["status"] == "committed"
    assert parse_csv(get_file(a, transfer + "/localization/export/csv"))[-1][-1] == "'=2+2"
    assert len(a.send(t + "/audit/events?action=transfer.commit")["items"]) == 2
    prior=next(row for row in a.send(t+"/dictionary")["items"] if row["name"]=="numbers/one")
    replace=upload(a,transfer+"/dictionary/preview?replace=true","replace.csv",source.replace(b",One,",b",Updated,"))
    a.send(transfer+"/batches/"+replace["id"]+"/commit","POST")
    a.send(t+"/dictionary/"+prior["id"],"PUT",{"editVersion":prior["editVersion"],"name":"one","group":"numbers","label":"Old"},412)
    assert ["numbers","one","Updated","true"] in parse_csv(get_file(a,transfer+"/dictionary/export/csv"))
    a.send(t+"/dictionary", "POST", {"group":"sales/eu","name":"-one","label":"'-10%","active":True})
    for ext in ("csv","xlsx"):
        data = get_file(a,transfer+"/dictionary/export/"+ext)
        preview = upload(a,transfer+"/dictionary/preview?replace=true","export."+ext,data)
        assert preview["status"]=="ready" and preview["update"]==3, preview
        a.send(transfer+"/batches/"+preview["id"]+"/commit","POST")
        assert ["sales/eu","'-one","''-10%","true"] in parse_csv(get_file(a,transfer+"/dictionary/export/csv"))
    for value in ("-10%","'-10%","''=x","  +1","a,b\"c","a\nb","a\r\nb","a\rb"):
        a.send(overrides,"PUT",{**localized,"value":value})
        data = get_file(a,transfer+"/localization/export/csv")
        stage = upload(a,loc_path,"roundtrip.csv",data)
        assert stage["status"]=="ready", stage
        a.send(transfer+"/batches/"+stage["id"]+"/commit","POST")
        assert a.send(t+"/localization?locale=en-US")["messages"]["nav.dashboard"]==value
    ambiguous=b"Locale,Key,Value\r\nen-US,nav.dashboard,'-10%\r\n"
    rejected=upload(a,loc_path,"legacy.csv",ambiguous)
    assert rejected["status"]=="invalid" and "单引号" in rejected["errors"][0]["error"]
    confirmed=upload(a,loc_path,"legacy.csv",ambiguous,literal_quotes=True)
    assert confirmed["status"]=="ready",confirmed
    a.send(transfer+"/batches/"+confirmed["id"]+"/commit","POST")
    assert a.send(t+"/localization?locale=en-US")["messages"]["nav.dashboard"]=="'-10%"
    if database is not None:
        with closing(sqlite3.connect(database)) as db, db:
            assert db.execute("SELECT normalized FROM vnext_transfer_batches WHERE id=?", (int(fresh["id"]),)).fetchone() == ("",)
    print("PASS: localized UI catalog, account preference and tenant override, templates with immutable versions/plain preview, durable CSV/XLSX preflight, error CSV, isolation, stale commit, and idempotent cancellation/commit.")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as d:
        folder = pathlib.Path(d)
        database = folder / "db.sqlite3"
        postgres = os.getenv("CONSOLEKIT_CONTENT_TEST_POSTGRES", "")
        env = {"ASPNETCORE_ENVIRONMENT": "Development", "Console__Db": str(database),
               "Console__KeyDirectory": str(folder / "keys"), "Console__JobsEnabled": "false",
               "ConnectionStrings__Postgres": postgres}
        for tenant in ("alpha", "beta"):
            run_app([DOTNET, str(APP), "bootstrap", tenant, tenant, f"owner-{tenant}@example.test"],
                    cwd=ROOT, env=env, input=PASSWORD + "\n", text=True, check=True)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            url = f"http://127.0.0.1:{sock.getsockname()[1]}"
        with open(folder / "log", "w+") as log, start_app([DOTNET, str(APP)], cwd=ROOT,
                env={**env, "ASPNETCORE_URLS": url}, stdout=log, stderr=log) as server:
            try:
                for _ in range(100):
                    try:
                        if Browser(url).send("/healthz").get("status") == "ok":
                            break
                    except (OSError, AssertionError):
                        time.sleep(.1)
                else:
                    raise AssertionError("server did not become ready")
                tests(url, None if postgres else database)
            except BaseException:
                log.seek(0)
                print(log.read()[-8000:])
                raise
            finally:
                server.terminate()
                try:
                    server.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    server.kill()
                    server.wait()
