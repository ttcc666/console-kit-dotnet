# 覆盖平台功能的 HTTP 流程，核对启用条件与实际响应。
"""Real local ASP.NET HTTP checks for API reference UI and IP rate limiting."""
from test_appsettings import run_app, start_app
import http.client, json, os, pathlib, socket, subprocess, tempfile, time

root=pathlib.Path(__file__).resolve().parents[1]
dotnet=os.getenv("DOTNET","dotnet")
dll=root/"Server/bin/Debug/net10.0/Server.dll"

with tempfile.TemporaryDirectory() as temporary:
    d=pathlib.Path(temporary)
    with socket.socket() as listener:
        listener.bind(("127.0.0.1",0))
        port=listener.getsockname()[1]
    env={"ASPNETCORE_ENVIRONMENT":"Development","ASPNETCORE_URLS":f"http://127.0.0.1:{port}",
         "Console__Db":str(d/"data.sqlite3"),"Console__KeyDirectory":str(d/"keys"),
         "Console__JobsEnabled":"false","RateLimit__ApiPerMinute":"10"}
    def req(path,headers=None):
        """获取平台测试路径的 HTTP 状态及原始响应。

        Args:
            path: 相对于测试服务根地址的请求路径。
            headers: 要随请求发送的 HTTP 头。

        Returns:
            状态码和响应字节组成的二元组。
        """
        con=http.client.HTTPConnection("127.0.0.1",port,timeout=6)
        try:
            con.request("GET",path,headers=headers or {})
            res=con.getresponse()
            return res.status,res.read()
        finally:con.close()
    with open(d/"log","w+") as log:
        p=start_app([dotnet,str(dll)],cwd=root/"Server",env=env,stdout=log,stderr=log)
        try:
            for _ in range(50):
                try:
                    if req("/healthz")[0]==200:break
                except OSError:time.sleep(.12)
            else:raise RuntimeError("Failed to launch")
            status,payload=req("/openapi/v1.json")
            assert status==200,(status,payload[:300])
            schema=json.loads(payload)
            assert schema["openapi"].startswith("3.0.")
            assert "/api/t/{tenant}/announcements" in schema["paths"]
            status,swagger=req("/swagger/index.html")
            assert status==200 and b"Console Kit Swagger" in swagger,(status,swagger[:150])
            status,knife=req("/knife4j/index.html")
            assert status==200 and (b"knife4j" in knife.lower() or b"swagger" in knife.lower()),(status,knife[:150])
            assert req("/api/operations/monitor")[0]==401
            assert req("/api/platform/access-logs")[0]==401
            statuses=[req("/api/csrf",{"X-Forwarded-For":f"192.0.2.{i+1}","X-ConsoleKit-Resolved-Client":f"198.51.100.{i+1}"})[0] for i in range(13)]
            assert statuses[0]==200 and 429 in statuses,statuses
            print("PASS: OpenAPI + Swagger + Knife4j assets, ops authorization, and enforced IP rate limiting without trusting client-supplied IP headers")
        except BaseException:
            log.seek(0);print(log.read()[-6000:]);raise
        finally:
            p.terminate()
            try:p.wait(timeout=8)
            except subprocess.TimeoutExpired:p.kill();p.wait()
