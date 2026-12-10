# 连接真实 SignalR 端点，检查心跳、公告、租户隔离及会话撤销。
"""HTTP and real SignalR WebSocket test. Install 'websockets' for this test only."""
from test_appsettings import run_app, start_app
import asyncio, base64, contextlib, hashlib, hmac, http.cookiejar, json, os, pathlib, socket, subprocess, tempfile, time, urllib.error, urllib.request
from websockets.asyncio.client import connect
ROOT=pathlib.Path(__file__).resolve().parents[1]
DOTNET=os.getenv("DOTNET","dotnet")
DLL=ROOT/"Server/bin/Debug/net10.0/Server.dll"
PASSWORD="Realtime-Only!412"
RS=chr(30)
def otp(secret):
    """根据 Base32 密钥和当前 30 秒时间窗口计算 TOTP。

    Args:
        secret: 验证器注册时取得的 Base32 密钥。

    Returns:
        保留前导零的六位验证码字符串。
    """
    key=base64.b32decode(secret+'='*((8-len(secret)%8)%8))
    mac=hmac.new(key,(int(time.time())//30).to_bytes(8,'big'),hashlib.sha1).digest()
    offset=mac[-1]&15
    return f"{(int.from_bytes(mac[offset:offset+4],'big')&0x7fffffff)%1000000:06d}"
class Client:
    def __init__(self,base):
        """为单个测试浏览器创建独立的 Cookie 会话，并初始化请求所需的 CSRF 状态。

        Args:
            base: 测试服务的基础 URL。
        """
        self.base=base; self.token=""; self.jar=http.cookiejar.CookieJar()
        self.open=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.jar)).open
    def send(self,path,method="GET",obj=None,expected=200):
        """发送实时模块的 HTTP 请求，保留会话并核对预期状态。

        Args:
            path: 相对于测试服务根地址的请求路径。
            method: 请求使用的 HTTP 方法。
            obj: 要编码为 JSON 的请求对象。
            expected: 预期的 HTTP 状态码。

        Returns:
            已解析的 JSON 或未经解码的响应字节。

        Raises:
            AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
        """
        headers={"X-CSRF-TOKEN":self.token}
        if obj is not None: headers["Content-Type"]="application/json"
        req=urllib.request.Request(self.base+path,data=json.dumps(obj).encode() if obj is not None else None,headers=headers,method=method)
        try: res=self.open(req,timeout=5)
        except urllib.error.HTTPError as err:res=err
        with res:
            payload=res.read()
            assert res.status==expected,(path,method,res.status,payload)
            return json.loads(payload) if payload and "application/json" in res.headers.get("Content-Type","") else payload
    def refresh(self):
        """从 /api/csrf 读取当前会话令牌，供后续写请求使用。"""
        self.token=self.send("/api/csrf")["token"]
    def signin(self,email):
        """使用测试密码登录指定邮箱，并刷新登录后的 CSRF 令牌。

        Args:
            email: 参与测试的账号邮箱。
        """
        self.refresh();self.send("/api/login","POST",{"email":email,"password":PASSWORD},204);self.refresh()
    def enroll(self):
        """为实时测试会话注册并确认 TOTP 验证器。"""
        setup=self.send("/api/security/enroll/start","POST",{"password":PASSWORD})
        self.send("/api/security/enroll/confirm","POST",{"code":otp(setup["secret"])})
        self.refresh()
    def cookies(self):
        """将当前 Cookie 容器序列化为 WebSocket 握手所需的请求头值。

        Returns:
            以分号分隔的 Cookie 名值对。
        """
        return "; ".join(c.name+"="+c.value for c in self.jar)

async def frames(ws):
    """从 WebSocket 数据中拆分由记录分隔符终止的 SignalR 消息。

    Args:
        ws: 正在接收消息的 WebSocket。

    Yields:
        每条非空消息解析后的 JSON 对象。

    Raises:
        TimeoutError: 等待下一条 WebSocket 消息超过四秒。
    """
    for _ in range(8):
        chunk=await asyncio.wait_for(ws.recv(),timeout=4)
        for part in chunk.split(RS):
            if part.strip():yield json.loads(part)

@contextlib.asynccontextmanager
async def hub(client,tenant):
    """打开租户实时连接并执行 SignalR 握手，在上下文退出时关闭连接。

    Args:
        client: 携带当前用户 Cookie 的测试客户端。
        tenant: 目标租户的标识。

    Yields:
        握手后的 WebSocket 连接。
    """
    url=client.base.replace("http://","ws://")+"/hubs/admin?tenant="+tenant
    async with connect(url, additional_headers={"Cookie":client.cookies()}) as ws:
        await ws.send(json.dumps({"protocol":"json","version":1})+RS)
        async for msg in frames(ws):
            if msg=={}: break
        yield ws

async def test(base):
    """连接租户实时服务，核对在线状态、断线清理以及重连后的心跳响应。

    Args:
        base: 测试服务的基础 URL。
    """
    owner=Client(base);owner.signin("owner@example.test");owner.enroll()
    outsider=Client(base);outsider.signin("outsider@example.test");outsider.enroll()
    path="/api/t/alpha"
    token=owner.send(path+"/invite","POST",{"email":"reader@example.test"})["path"].split("=",1)[1]
    member=Client(base);member.refresh()
    member.send("/api/invite/accept","POST",{"token":token,"password":PASSWORD});member.refresh()
    owner.send(path+"/config","POST",{"name":"workspace.title","value":"测试工作台"})
    outsider.send(path+"/announcements",expected=404)
    member.send(path+"/announcements","POST",{"title":"not allowed","body":"test"},403)
    async with hub(member,"alpha") as ws:
        await ws.send(json.dumps({"type":1,"invocationId":"1","target":"Heartbeat","arguments":[]})+RS)
        async for msg in frames(ws):
            if msg.get("invocationId")=="1":
                assert msg["result"] is True;break
        live=owner.send(path+"/online")["items"]
        row=next(r for r in live if r["email"]=="reader@example.test")
    for _ in range(50):
        if not owner.send(path+"/online")["items"]:break
        await asyncio.sleep(0.1)
    else:raise AssertionError("Disconnected session remained online")
    async with hub(member,"alpha") as ws:
        await ws.send(json.dumps({"type":1,"invocationId":"2","target":"Heartbeat","arguments":[]})+RS)
        async for msg in frames(ws):
            if msg.get("invocationId")=="2":
                assert msg["result"] is True
                break
        else:raise AssertionError("Reconnected client did not receive a heartbeat reply")
        assert [r["id"] for r in owner.send(path+"/online")["items"]]==[row["id"]]
        home=owner.send(path+"/dashboard")
        assert home["online"]==1 and home["members"]==2 and len(home["days"])==7 and home["title"]=="测试工作台"
        written=owner.send(path+"/announcements","POST",{"title":"维护通知","body":"演练内容"},201)
        async for msg in frames(ws):
            if msg.get("target","").lower()=="announcementchanged":break
        assert member.send(path+"/announcements")["items"][0]["title"]=="维护通知"
        owner.send(path+"/announcements/"+written["id"],"DELETE",expected=204)
        assert member.send(path+"/announcements")["items"]==[]
        owner.send(path+"/config","POST",{"name":"announcements.enabled","value":"false"})
        assert owner.send(path+"/announcements")["canPublish"] is False
        owner.send(path+"/announcements","POST",{"title":"不可发布","body":"租户设置测试"},409)
        owner.send(path+"/online/"+row["id"],"DELETE",expected=204)
        member.send("/api/me",expected=401)
        logs=owner.send(path+"/access-logs")["items"]
        assert any(x["event"]=="workspace.enter" for x in logs) and any(x["event"]=="workspace.session_revoked" for x in logs)
        outsider.send("/api/platform/access-logs",expected=403)
    member.signin("reader@example.test")
    async with hub(member,"alpha") as ws:
        await ws.send(json.dumps({"type":1,"invocationId":"3","target":"Heartbeat","arguments":[]})+RS)
        async for msg in frames(ws):
            if msg.get("invocationId")=="3":
                assert msg["result"] is True
                break
        assert owner.send(path+"/dashboard")["online"]==1
        member.send("/api/logout","POST",expected=204)
        assert owner.send(path+"/dashboard")["online"]==0
        assert owner.send(path+"/online")["items"]==[]
    print("PASS: real SignalR handshake/heartbeat, dashboard, tenant isolation, announcement notifications, forced session revocation and scoped access logs")

with tempfile.TemporaryDirectory() as temporary:
    d=pathlib.Path(temporary)
    with socket.socket() as s:
        s.bind(("127.0.0.1",0))
        base="http://127.0.0.1:"+str(s.getsockname()[1])
    env={"ASPNETCORE_ENVIRONMENT":"Development","ASPNETCORE_URLS":base,
         "Console__Db":str(d/"data.sqlite3"),"Console__KeyDirectory":str(d/"keys"),"Console__JobsEnabled":"false"}
    def cli(*args,**kw):
        """在实时测试的配置环境中执行服务端命令。

        Args:
            *args: 依次传给服务端命令的参数。
            **kw: 子进程启动选项，如输入、输出与工作目录。

        Returns:
            执行完成的子进程结果。
        """
        return run_app([DOTNET,str(DLL),*args],cwd=ROOT/"Server",env=env,check=True,text=True,**kw)
    cli("bootstrap","alpha","Alpha","owner@example.test",input=PASSWORD+"\n")
    cli("bootstrap","beta","Beta","outsider@example.test",input=PASSWORD+"\n")
    with open(d/"log","w+") as log:
        p=start_app([DOTNET,str(DLL)],cwd=ROOT/"Server",env=env,stdout=log,stderr=log)
        try:
            for _ in range(50):
                try:
                    if Client(base).send("/healthz")["status"]=="ok":break
                except OSError:time.sleep(.1)
            else:raise RuntimeError("workbench did not start")
            asyncio.run(test(base))
        except BaseException:
            log.seek(0);print(log.read()[-4500:]);raise
        finally:
            p.terminate()
            try:p.wait(timeout=8)
            except subprocess.TimeoutExpired:p.kill();p.wait()
