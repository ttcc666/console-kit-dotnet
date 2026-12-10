# 启动测试实例，比对错误响应和分页数据的 HTTP 契约。
"""Cross-module HTTP checks for every existing paged collection and normalized API errors."""
from contextlib import contextmanager
import json, os, pathlib, socket, subprocess, tempfile, time
import urllib.parse, urllib.request, urllib.error
from invites import APP, DOTNET, PASSWORD, Browser
from test_appsettings import run_app, start_app


@contextmanager
def instance(limit=600, seed=False):
    """创建临时配置并启动 API 测试实例，在健康检查通过后交给调用方，退出时终止进程。

    Args:
        limit: 测试实例每分钟允许的 API 请求数。
        seed: 是否创建测试租户、所有者及平台管理员。

    Yields:
        运行中实例的回环基础地址。

    Raises:
        AssertionError: 服务未能在轮询期限内通过健康检查。
    """
    with tempfile.TemporaryDirectory() as d:
        d=pathlib.Path(d)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1",0))
            url=f"http://127.0.0.1:{sock.getsockname()[1]}"
        opts={"ASPNETCORE_URLS":url,"Console__Db":str(d/"db.sqlite"),"Console__KeyDirectory":str(d/"keys"),
              "Console__JobsEnabled":False,"RateLimit__ApiPerMinute":limit,"RateLimit__CredentialPermitLimit":100}
        if seed and os.getenv("CONSOLEKIT_API_TEST_POSTGRES"):
            opts["ConnectionStrings__Postgres"]=os.environ["CONSOLEKIT_API_TEST_POSTGRES"]
        if seed:
            for tenant,mail in (("alpha","owner@example.test"),("beta","other@example.test")):
                run_app([DOTNET,str(APP),"bootstrap",tenant,tenant,mail],env=opts,input=PASSWORD+"\n",text=True,check=True,capture_output=True)
            run_app([DOTNET,str(APP),"platform-admin","owner@example.test"],env=opts,check=True,capture_output=True)
        with (d/"log").open("w+") as log:
            process=start_app([DOTNET,str(APP)],env=opts,stdout=log,stderr=subprocess.STDOUT)
            try:
                for _ in range(60):
                    try:
                        if Browser(url).send("/healthz")["status"]=="ok":break
                    except (OSError, AssertionError):time.sleep(.2)
                else:raise AssertionError("server did not start")
                yield url
            except BaseException:
                log.seek(0)
                print(log.read()[-12000:])
                raise
            finally:
                process.terminate()
                try:process.wait(timeout=10)
                except subprocess.TimeoutExpired:process.kill();process.wait()


def problem(body,status,code=None):
    """核对 Problem Details 状态、标题、错误字典、跟踪标识和业务错误码。

    Args:
        body: 已解码的 Problem Details 响应正文。
        status: 操作预期的 HTTP 响应码。
        code: 指定时必须与响应一致的业务错误码。

    Raises:
        AssertionError: 错误响应字段、业务码或状态与预期不符。
    """
    assert body["status"]==status,body
    assert body["type"]=="about:blank" and body["title"]==body["error"],body
    assert isinstance(body["errors"],dict) and body["traceId"] and body["code"],body
    if code:assert body["code"]==code,body


def page(payload,number=1,size=2):
    """核对分页元数据、项目数量上限以及旧字段 hasMore 已移除。

    Args:
        payload: 已解码的分页响应对象。
        number: 预期页码，从 1 开始。
        size: 预期每页最多包含的条目数。

    Returns:
        已经校验的 items 列表。

    Raises:
        AssertionError: 分页元数据、条目列表或兼容性检查失败。
    """
    assert payload["page"]==number and payload["pageSize"]==size,payload
    assert payload["total"] >= 0 and payload["totalPages"] == (payload["total"] + size - 1) // size,payload
    assert payload["hasNext"] == (number < payload["totalPages"]),payload
    assert isinstance(payload["hasNext"],bool) and isinstance(payload["items"],list) and len(payload["items"])<=size,payload
    assert "hasMore" not in payload,payload
    return payload["items"]


def contracts(base):
    """使用匿名、租户和平台会话核对分页、权限错误、路由错误与并发冲突的响应契约。

    Args:
        base: 测试服务的基础 URL。
    """
    t="/api/t/alpha"
    anon=Browser(base)
    problem(anon.send(t+"/m/roles",expected=404),404,"not_found")
    problem(anon.send(t+"/announcements",expected=401),401,"unauthenticated")
    problem(anon.send("/api/no-such-path",expected=404),404,"not_found")
    try:urllib.request.urlopen(urllib.request.Request(base+"/api/me",method="PUT"),timeout=5)
    except urllib.error.HTTPError as ex:
        assert ex.code==405 and "GET" in ex.headers.get("Allow",""),ex
        problem(json.load(ex),405,"method_not_allowed")
    else:raise AssertionError("unsupported method was accepted")

    a,b=Browser(base),Browser(base)
    a.owner_session("owner@example.test")
    b.owner_session("other@example.test")
    problem(b.send("/api/platform/tenants",expected=403),403,"forbidden")
    problem(b.send(t+"/positions",expected=404),404,"not_found")
    request=lambda path,params:a.send(path+"?"+urllib.parse.urlencode(params))
    posts=[{"title":name,"body":"body"} for name in ["first","two","Third"]]
    for record in posts:a.send(t+"/announcements","POST",record,201)
    one=request(t+"/announcements",{"pageSize":2})
    two=request(t+"/announcements",{"page":2,"pageSize":2})
    assert one["total"] == two["total"] == 3 and one["totalPages"] == two["totalPages"] == 2
    beyond=request(t+"/announcements",{"page":3,"pageSize":2})
    assert beyond["total"] == 3 and not page(beyond,3)
    assert len(page(one))==2 and one["hasNext"] and len(page(two,2))==1 and not two["hasNext"]
    assert not {item["id"] for item in one["items"]}&{item["id"] for item in two["items"]}
    assert page(request(t+"/announcements",{"pageSize":2,"q":"THIRD"}))[0]["title"]=="Third"
    assert not page(request(t+"/announcements",{"pageSize":2,"from":int(time.time())+180}))
    config=a.send(t+"/config","POST",{"name":"workspace.title","value":"A"})
    a.send(t+"/config/"+config["id"],"PUT",{"name":"workspace.title","value":"B"})
    problem(a.send(t+"/config/"+config["id"]+"/history/1/rollback","POST",{"expectedVersion":1},412),412,"version_conflict")
    template=a.send(t+"/templates","POST",{"key":"salute","name":"greeting","channel":"text","subject":"","body":"test"},201)
    job=a.send(t+"/jobs","POST",{"name":"job","taskType":"readiness_check","scheduleMode":"interval","minutes":60})
    urls=[t+path for path in (
        "/ownership","/jobs/recipients","/access-logs","/announcements","/online","/invitations","/positions","/directory/members",
        "/files","/transfers","/templates","/templates/"+template["id"]+"/versions","/localization/overrides",
        "/config/"+config["id"]+"/history","/jobs/"+job["id"]+"/runs","/audit/events","/audit/failures","/delivery")]
    urls+=["/api/platform/tenants","/api/platform/users","/api/platform/access-logs","/api/platform/audit/failures","/api/security/sessions"]
    urls += [t+"/"+k for k in ("members","roles","departments","dictionary","config","inbox","jobs")]
    for path in urls:
        page(request(path,{"pageSize":2}))
        filtered=page(request(path,{"pageSize":2,"q":"Unique-No-Match-90452"}))
        assert not filtered,(path,filtered)
        bad_page=a.send(path+"?pageSize=101",expected=400)
        problem(bad_page,400,"validation_failed")
        assert "pageSize" in bad_page["errors"],bad_page
    for query in ("page=abc","page=0","from=10&to=1","from=-1"):
        problem(a.send(t+"/announcements?"+query,expected=400),400,"validation_failed")
    bad=a.send(t+"/announcements","POST",{"title":"","body":""},400)
    problem(bad,400)


if __name__=="__main__":
    with instance(seed=True) as base:contracts(base)
    with instance(limit=10) as base:
        browser=Browser(base)
        for _ in range(10):browser.send("/api/csrf")
        problem(browser.send("/api/csrf",expected=429),429,"rate_limit")
    print("PASS: paged collections, size and server filtering, default handling, 400/401/403/404/405/412/429 problem response.")
