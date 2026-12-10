# 验证应用从指定配置文件读取设置，避免环境覆盖改变启动结果。
"""Real process regression: JSON wins even with conflicting environment and runtime flags."""
import http.client, json, os, pathlib, socket, subprocess, tempfile, time
from test_appsettings import directory
root=pathlib.Path(__file__).resolve().parents[1]
dotnet=os.getenv("DOTNET","dotnet")
dll=root/"Server/bin/Debug/net10.0/Server.dll"

def free():
    """通过回环套接字获取当前可用端口，然后释放绑定。

    Returns:
        系统分配的临时端口号。
    """
    with socket.socket() as s:
        s.bind(("127.0.0.1",0))
        return s.getsockname()[1]

with tempfile.TemporaryDirectory() as temp:
    d=pathlib.Path(temp); expected=free(); injected=free()
    while injected==expected:injected=free()
    actual=d/"json.sqlite3"; wrong=d/"environment.sqlite3"
    work=directory({"Console__Db":str(actual),"Console__KeyDirectory":str(d/"keys"),
        "Console__JobsEnabled":"false","Kestrel__Endpoints__Http__Url":f"http://127.0.0.1:{expected}",
        "Auth__PasswordMinLength":"18","Realtime__HeartbeatSeconds":"19","RateLimit__ApiPerMinute":"10"})
    # A legacy environment-specific file must not even be parsed.
    (work/"appsettings.Development.json").write_text("{ deliberately broken }",encoding="utf-8")
    env={**os.environ,"ASPNETCORE_ENVIRONMENT":"Production","ASPNETCORE_URLS":f"http://127.0.0.1:{injected}",
         "Kestrel__Endpoints__Http__Url":f"http://127.0.0.1:{injected}","Console__Db":str(wrong),
         "ConnectionStrings__Postgres":"Host=invalid.invalid;Database=wrong",
         "Auth__PasswordMinLength":"77","Realtime__HeartbeatSeconds":"38","RateLimit__ApiPerMinute":"99"}
    def call(path,port=expected):
        """向测试配置指定的本地端口发出请求并读取完整响应。

        Args:
            path: 相对于测试服务根地址的请求路径。
            port: 本地测试服务的监听端口。

        Returns:
            HTTP 状态码和正文字节。
        """
        c=http.client.HTTPConnection("127.0.0.1",port,timeout=3)
        try:
            c.request("GET",path)
            r=c.getresponse();return r.status,r.read()
        finally:c.close()
    with open(d/"log","w+") as log:
        p=subprocess.Popen([dotnet,str(dll),"--urls",f"http://127.0.0.1:{injected}"],cwd=work,env=env,stdout=log,stderr=log)
        try:
            for _ in range(80):
                try:
                    if call("/healthz")[0]==200:break
                except OSError:time.sleep(.1)
            else:raise AssertionError("App did not start on JSON endpoint")
            status,body=call("/api/csrf")
            parsed=json.loads(body)
            assert status==200 and parsed["passwordMinLength"]==18 and parsed["heartbeatSeconds"]==19
            assert call("/openapi/v1.json")[0]==200
            assert call("/appsettings.json")[0]==404 and call("/appsettings.Local.json")[0]==404
            assert actual.exists() and not wrong.exists()
            try:call("/healthz",injected)
            except OSError:pass
            else:raise AssertionError("Host unexpectedly honored non-JSON URL")
            result=[call("/api/csrf")[0] for _ in range(12)]
            assert result.count(200)==9 and 429 in result,result
            print("PASS: HTTP binds to JSON port, JSON database/security/limits win, conflicting env/CLI ignored.")
        except BaseException:
            log.seek(0);print(log.read()[-6000:]);raise
        finally:
            p.terminate()
            try:p.wait(timeout=8)
            except subprocess.TimeoutExpired:p.kill();p.wait()
