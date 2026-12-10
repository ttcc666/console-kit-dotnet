# 验证通知批次的投递、分页和编辑并发控制。
"""Real HTTP fixture: durable inbox delivery, string IDs, paging and concurrent edit."""
import os, pathlib, subprocess, tempfile, time, uuid
import sqlite3
from contextlib import closing
from test_appsettings import run_app,start_app

if __name__=="__main__":
    import base64, hmac, struct, json, socket, urllib.request, urllib.error, http.cookiejar
    root=pathlib.Path(__file__).resolve().parents[1]
    dll=root/"Server/bin/Debug/net10.0/Server.dll"
    dotnet=os.environ.get("DOTNET","dotnet")
    with tempfile.TemporaryDirectory(prefix="delivery-vnext-") as tmp:
        with socket.socket() as s:s.bind(("127.0.0.1",0));port=s.getsockname()[1]
        base=f"http://127.0.0.1:{port}"
        opts={"ASPNETCORE_URLS":base,"Console__Db":f"{tmp}/test.sqlite","Console__KeyDirectory":f"{tmp}/keys",
              "Console__JobsEnabled":False,"Delivery__DispatchIntervalSeconds":1}
        password="DeliveryTests-2026!"
        for tenant,email in [("a","a@example.test"),("b","b@example.test")]:
            run_app([dotnet,str(dll),"bootstrap",tenant,tenant,email],env=opts,input=password+"\n",text=True,check=True,capture_output=True)
        with open(f"{tmp}/app.log","w+") as log:
            p=start_app([dotnet,str(dll)],env=opts,stdout=log,stderr=subprocess.STDOUT)
            try:
                browser=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
                csrf=None
                def request(path,method="GET",data=None,expect=200):
                    """向投递测试实例发送请求并核对接口返回状态。

                    Args:
                        path: 相对于测试服务根地址的请求路径。
                        method: 请求使用的 HTTP 方法。
                        data: 要发送的请求体。
                        expect: 预期的 HTTP 响应码。

                    Returns:
                        响应 JSON；空正文返回 None。

                    Raises:
                        AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
                    """
                    r=urllib.request.Request(base+path,data=None if method=="GET" else json.dumps(data or {}).encode(),method=method)
                    if method!="GET":r.add_header("Content-Type","application/json");r.add_header("X-CSRF-TOKEN",csrf)
                    try: res=browser.open(r,timeout=3)
                    except urllib.error.HTTPError as error: res=error
                    with res:
                        raw=res.read()
                        assert res.status==expect,(path,res.status,raw)
                        return json.loads(raw) if raw else None
                for _ in range(70):
                    try:
                        request("/healthz/ready");break
                    except OSError:time.sleep(.15)
                csrf=request("/api/csrf")["token"]
                request("/api/login","POST",{"email":"a@example.test","password":password},204)
                csrf=request("/api/csrf")["token"]
                factor=request("/api/security/enroll/start","POST",{"password":password})["secret"]
                key=base64.b32decode(factor+"="*((8-len(factor)%8)%8))
                value=hmac.digest(key,struct.pack(">Q",int(time.time())//30),"sha1")
                off=value[-1]&15
                code=str((int.from_bytes(value[off:off+4],"big")&0x7fffffff)%1000000).zfill(6)
                request("/api/security/enroll/confirm","POST",{"code":code})
                csrf=request("/api/csrf")["token"]
                prefix="/api/t/a"
                req={"title":"工程通知","body":"Background dispatch","audience":"all","requestId":str(uuid.uuid4())}
                queued=request(prefix+"/delivery","POST",req,202)
                did=queued["id"];assert isinstance(did,str) and did.isdecimal()
                assert request(prefix+"/delivery","POST",req,202)["id"]==did
                request(prefix+"/delivery","POST",{**req,"title":"different"},409)
                for _ in range(40):
                    detail=request(f"{prefix}/delivery/{did}")
                    if detail["item"]["status"]=="complete": break
                    time.sleep(.15)
                assert detail["item"]["status"]=="complete",detail
                assert detail["item"]["receiptCount"]==1
                assert sum(row["id"]==did for row in request(prefix+"/inbox")["items"])==1
                request("/api/t/b/delivery/{}".format(did),expect=404)
                assert request(prefix+"/delivery?pageSize=0",expect=400)["code"]=="validation_failed"
                assert request(prefix+"/delivery?q="+urllib.parse.quote("工程"))["items"][0]["id"]==did
                roles=[request(prefix+"/roles","POST",{"name":name,"grants":[]})["id"] for name in ("First","Second")]
                owner=next(m["id"] for m in request(prefix+"/members")["items"] if m["owner"])
                with closing(sqlite3.connect(opts["Console__Db"])) as sql, sql:
                    sql.executemany("INSERT INTO member_roles(t,u,r) VALUES('a',?,?)",[(owner,role) for role in roles])
                role_request={**req,"requestId":str(uuid.uuid4()),"audience":"role","target":roles[0]}
                original=request(prefix+"/delivery","POST",role_request,202)["id"]
                request(prefix+"/delivery","POST",{**role_request,"target":roles[1]},409)
                with closing(sqlite3.connect(opts["Console__Db"])) as sql, sql:
                    sql.execute("DELETE FROM member_roles WHERE t='a' AND u=? AND r=?",(owner,roles[0]))
                assert request(prefix+"/delivery","POST",role_request,202)["id"]==original
                # Previous run delivered to an account that is now inactive; only the owner is due this time.
                with closing(sqlite3.connect(opts["Console__Db"])) as sql, sql:
                    inactive=sql.execute("SELECT id FROM accounts WHERE email='b@example.test'").fetchone()[0]
                    sql.execute("INSERT INTO members(t,u,active,owner) VALUES('a',?,0,0)",(inactive,))
                    sql.execute("UPDATE inbox SET u=? WHERE t='a' AND id=?",(inactive,did))
                    sql.execute("UPDATE delivery_batches SET status='partial', recipients=?, failed_count=1 WHERE id=?",
                                (json.dumps([owner,inactive]),int(did)))
                request(f"{prefix}/delivery/{did}/retry","POST",expect=202)
                for _ in range(40):
                    result=request(f"{prefix}/delivery/{did}")["item"]
                    if result["status"]=="complete": break
                    time.sleep(.15)
                assert (result["status"],result["receiptCount"],result["failedCount"])==("complete",2,0),result
                created=request(prefix+"/departments","POST",{"name":"engineering"})
                rid=created["id"];assert rid.isdecimal()
                saved=request(prefix+"/departments")["items"][0]
                data={"name":"platform","editVersion":saved["editVersion"]}
                request(prefix+"/departments/"+rid,"PUT",data)
                assert request(prefix+"/departments/"+rid,"PUT",data,412)["code"]=="version_conflict"
            except Exception:
                log.seek(0);print(log.read());raise
            finally:
                p.terminate();p.wait(timeout=10)
    print("delivery / pagination / Snowflake / optimistic concurrency: OK")
