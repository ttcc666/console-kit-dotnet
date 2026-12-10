# 验证审计差异及任务调度行为，包括错过触发时刻与运行记录持久化。
"""Real loopback HTTP against A5/A7, with isolated SQLite and staged timestamps."""
import csv
from contextlib import closing
import datetime as dt
import io
import json
import pathlib
import socket
import sqlite3
import tempfile
import time
import urllib.error

from invites import APP, DOTNET, PASSWORD, ROOT, Browser, token_of
from test_appsettings import run_app, start_app


def eventually(check):
    """反复调用检查函数，直到取得真值或超过重试期限。

    Args:
        check: 无参检查函数，其真值结果表示条件已满足。

    Returns:
        首次满足真值判断的检查结果。

    Raises:
        AssertionError: 在 80 次尝试内均未取得真值。
    """
    for _ in range(80):
        try:
            value = check()
            if value:
                return value
        except (OSError, urllib.error.URLError):
            pass
        time.sleep(0.15)
    raise AssertionError("expected condition not observed")


def tests(base, db):
    """使用测试服务与数据库核对运维接口、后台作业及持久化结果。

    Args:
        base: 测试服务的基础 URL。
        db: 测试实例使用的 SQLite 数据库路径。
    """
    a, b = Browser(base), Browser(base)
    a.owner_session("owner-alpha@example.test")
    b.owner_session("owner-beta@example.test")
    p = "/api/t/alpha"
    owner_id = next(x["id"] for x in a.send(p + "/members")["items"] if x["owner"])
    b.send(p + "/audit/events", expected=404)
    b.send(p + "/audit/export.csv", expected=404)

    role = a.send(p + "/roles", "POST", {"name": "Before", "grants": ["config:read"]})["id"]
    a.send(p + "/roles/" + role, "PUT", {"name": "After", "grants": []})
    hits = a.send(p + "/audit/events?module=roles&action=roles.update&actor=owner-alpha&outcome=recorded")["items"]
    row = next(x for x in hits if x["target"] == role)
    fields = {x["field"]: x for x in row["changes"]}
    assert fields["name"] == {"field": "name", "before": "Before", "after": "After"}
    assert fields["grants"]["before"] == ["config:read"] and not fields["grants"]["after"]
    assert not a.send(p + "/audit/events?outcome=failure&module=roles")["items"]

    # A seeded event proves field redaction and CSV formula neutralization.
    with closing(sqlite3.connect(db)) as c, c:
        seq = c.execute("INSERT INTO audit(seq,t,action,target,at) VALUES(9007199254740993,'alpha','export.fixture','=2+2',?) RETURNING seq",
                        (int(time.time()),)).fetchone()[0]
        c.execute("INSERT INTO audit_details(seq,before_json,after_json) VALUES(?,?,?)",
                  (seq, '{"password":"SHOULD_NEVER_LEAVE","label":"A"}', '{"password":"STILL_SECRET","label":"B"}'))
    history = a.send(p + "/audit/events?module=export")["items"]
    assert not any(word in json.dumps(history) for word in ("SHOULD_NEVER_LEAVE", "STILL_SECRET"))
    assert {x["field"] for x in history[0]["changes"]} == {"label"}
    with a.client.open(base + p + "/audit/export.csv?module=export", timeout=10) as res:
        assert res.status == 200 and res.headers["Content-Type"].startswith("text/csv")
        exported = list(csv.reader(io.StringIO(res.read().decode("utf-8-sig"))))
    assert len(exported) == 2 and exported[1][6] == "'=2+2"
    assert "SHOULD_NEVER_LEAVE" not in str(exported)

    inputs = {"name": "东京 Cron", "recipient": owner_id, "taskType": "tenant_summary",
              "scheduleMode": "cron", "cron": "42 9 * * *", "timeZone": "Asia/Tokyo",
              "misfirePolicy": "skip", "enabled": True}
    a.send(p + "/jobs", "POST", {**inputs, "cron": "* * * * * *"}, 400)
    a.send(p + "/jobs", "POST", {**inputs, "cron": "99 * * * *"}, 400)
    a.send(p + "/jobs", "POST", {**inputs, "timeZone": "Mars/Olympus"}, 400)
    a.send(p + "/jobs", "POST", {**inputs, "taskType": "exec"}, 400)
    cid = a.send(p + "/jobs", "POST", inputs)["id"]
    created = next(x for x in a.send(p + "/jobs")["items"] if x["id"] == cid)
    assert created["task_type"] == "tenant_summary" and created["schedule_mode"] == "cron"
    assert created["time_zone"] == "Asia/Tokyo" and created["misfire_policy"] == "skip"
    utc_due = dt.datetime.fromtimestamp(created["due"], dt.timezone.utc)
    assert (utc_due.hour, utc_due.minute) == (0, 42)
    stale = int(time.time()) - 120
    with closing(sqlite3.connect(db)) as c, c:
        c.execute("UPDATE jobs SET due=? WHERE t='alpha' AND id=?", (stale, cid))
    eventually(lambda: a.send(p + "/audit/events?action=job.misfire_skipped")["items"])
    assert not a.send(p + f"/jobs/{cid}/runs")["items"]
    assert not any(x["name"] == inputs["name"] for x in a.send(p + "/inbox")["items"])
    run = a.send(p + f"/jobs/{cid}/run", "POST", expected=202)["id"]
    assert isinstance(run, str) and run.isdecimal()
    eventually(lambda: any(x["id"] == run and x["status"] == "succeeded" for x in a.send(p + f"/jobs/{cid}/runs")["items"]))
    note = next(x for x in a.send(p + "/inbox")["items"] if x["name"] == inputs["name"])
    assert "当前租户" in note["body"]

    rid = a.send(p + "/jobs", "POST", {"name": "数据库就绪", "taskType": "readiness_check",
        "scheduleMode": "interval", "minutes": 8, "misfirePolicy": "coalesce", "enabled": True})["id"]
    original_due = int(time.time()) + 60
    with closing(sqlite3.connect(db)) as c, c:
        c.execute("UPDATE jobs SET due=? WHERE t='alpha' AND id=?", (original_due, rid))
    edit = {"name":"重命名", "taskType":"readiness_check", "minutes":8, "enabled":True}
    a.send(p + "/jobs/" + rid, "PUT", edit)
    due = lambda: next(x["due"] for x in a.send(p + "/jobs")["items"] if x["id"] == rid)
    assert due() == original_due
    a.send(p + "/jobs/" + rid, "PUT", {**edit, "minutes":12})
    assert due() >= int(time.time()) + 715
    people = [(str(i), f"user{i:04d}@fixture.test") for i in range(1, 502)]
    with closing(sqlite3.connect(db)) as c, c:
        c.executemany("INSERT INTO accounts(id,email,hash) VALUES(?,?,'fixture')", people)
        c.executemany("INSERT INTO members(t,u) VALUES('alpha',?)", [(i,) for i,_ in people])
    recipients = p + "/jobs/recipients"
    last = a.send(recipients + "?q=user&pageSize=100&page=6&selected=1")
    assert last["items"] == [{"id":"501","name":"user0501@fixture.test"}] and last["hasNext"] is False
    assert last["selected"] == {"id":"1","name":"user0001@fixture.test","active":True}
    assert b.send("/api/t/beta/jobs/recipients?q=user&selected=1")["selected"] is None
    with closing(sqlite3.connect(db)) as c, c:
        c.execute("UPDATE members SET active=0 WHERE t='alpha' AND u='501'")
    inactive = a.send(recipients + "?q=user0501&selected=501")
    assert inactive["items"] == [] and inactive["selected"]["active"] is False
    # Any number of missed intervals coalesce into exactly one persisted run.
    with closing(sqlite3.connect(db)) as c, c:
        c.execute("UPDATE jobs SET due=? WHERE t='alpha' AND id=?", (stale - 5000, rid))
    eventually(lambda: a.send(p + "/audit/events?action=job.readiness_ok")["items"])
    runs = a.send(p + f"/jobs/{rid}/runs")["items"]
    assert len(runs)==1 and runs[0]["status"]=="succeeded" and runs[0]["trigger"]=="scheduled"
    assert not any(x["name"]=="数据库就绪" for x in a.send(p + "/inbox")["items"])
    print("PASS: field diff, audit filters/export sanitization, timezone cron, skipped/coalesced jobs, allowlisted handlers and persisted runs.")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as d:
        folder = pathlib.Path(d)
        database = folder / "db.sqlite3"
        env = {"ASPNETCORE_ENVIRONMENT": "Development", "Console__Db": str(database),
               "Console__KeyDirectory": str(folder / "keys"), "Console__JobsEnabled": "true",
               "Console__JobPollSeconds": "1", "ConnectionStrings__Postgres": ""}
        for tenant in ("alpha", "beta"):
            run_app([DOTNET, str(APP), "bootstrap", tenant, tenant, f"owner-{tenant}@example.test"],
                    cwd=ROOT, env=env, input=PASSWORD + "\n", text=True, check=True)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            url = f"http://127.0.0.1:{sock.getsockname()[1]}"
        with open(folder / "log", "w+") as log, start_app([DOTNET, str(APP)], cwd=ROOT,
                env={**env, "ASPNETCORE_URLS": url}, stdout=log, stderr=log) as server:
            try:
                eventually(lambda: Browser(url).send("/healthz").get("status")=="ok")
                tests(url, database)
            except BaseException:
                log.seek(0)
                print(log.read()[-7000:])
                raise
            finally:
                if server.poll() is None:
                    server.terminate()
