# 通过权限接口验证租户角色授予及访问边界。
"""HTTP regression for data permissions and owner-only route inventory."""
import base64, hmac, http.cookiejar, json, os, pathlib, secrets, socket, subprocess, sys, tempfile, time, urllib.error, urllib.request
ROOT=pathlib.Path(__file__).resolve().parents[5]
sys.path.insert(0,str(ROOT/"tests"))
from test_appsettings import run_app,start_app
DOTNET=os.getenv("DOTNET","dotnet")
DLL=pathlib.Path(os.getenv("PERMISSIONS_DLL",ROOT/"Server/bin/Debug/net10.0/Server.dll"))
PW="Local-scope-Tests-Only!492"

class Client:
    def __init__(self,base):
        """为单个测试浏览器创建独立的 Cookie 会话，并初始化请求所需的 CSRF 状态。

        Args:
            base: 测试服务的基础 URL。
        """
        self.base=base
        self.token=""
        self.opener=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    def call(self,path,method="GET",data=None,status=200,ctype="application/json"):
        """发送权限测试请求，检查 HTTP 状态并按内容类型解析正文。

        Args:
            path: 相对于测试服务根地址的请求路径。
            method: 请求使用的 HTTP 方法。
            data: 要发送的请求体。
            status: 操作预期的 HTTP 响应码。
            ctype: 用于发送正文的 Content-Type。

        Returns:
            解析后的 JSON 或原始响应字节。

        Raises:
            AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
        """
        headers={"X-CSRF-TOKEN":self.token} if method!="GET" else {}
        if data is not None:
            headers["Content-Type"]=ctype
            if not isinstance(data,bytes):data=json.dumps(data).encode()
        req=urllib.request.Request(self.base+path,method=method,data=data,headers=headers)
        try:res=self.opener.open(req,timeout=12)
        except urllib.error.HTTPError as e:res=e
        with res:
            raw=res.read()
            assert res.status==status,(path,method,res.status,raw[:300])
            return json.loads(raw) if raw and "json" in res.headers.get("Content-Type","") else raw
    def refresh(self):
        """从 /api/csrf 读取当前会话令牌，供后续写请求使用。"""
        self.token=self.call("/api/csrf")["token"]
    def login_owner(self,email):
        """使用所有者账号登录，完成验证器注册后刷新 CSRF 令牌。

        Args:
            email: 参与测试的账号邮箱。
        """
        self.refresh()
        self.call("/api/login","POST",{"email":email,"password":PW},204)
        self.refresh()
        mfa=self.call("/api/security/enroll/start","POST",{"password":PW})
        digest=hmac.digest(base64.b32decode(mfa["secret"]),(int(time.time())//30).to_bytes(8,"big"),"sha1")
        offset=digest[-1]&15
        code=(int.from_bytes(digest[offset:offset+4],"big")&0x7fffffff)%1000000
        self.call("/api/security/enroll/confirm","POST",{"code":f"{code:06d}"})
        self.refresh()
    def upload(self,base,title,status=201):
        """以给定标题构造测试文件并上传至指定租户的文件接口。

        Args:
            base: 租户 API 路径前缀。
            title: 用作测试文件名和正文的标题。
            status: 操作预期的 HTTP 响应码。

        Returns:
            该接口返回的响应正文。
        """
        boundary="consolekit-"+secrets.token_hex(8)
        body=(f"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"{title}\"\r\n"
              f"Content-Type: application/octet-stream\r\n\r\n{title}\r\n--{boundary}--\r\n").encode()
        return self.call(base+"/files","POST",body,status,"multipart/form-data; boundary="+boundary)

def run():
    """启动双租户权限场景，检查角色授权、部门范围与文件可见性。

    Raises:
        SystemExit: 未找到权限测试依赖的服务端程序集。
    """
    if not DLL.is_file():raise SystemExit("Build Server first or set PERMISSIONS_DLL.")
    with tempfile.TemporaryDirectory() as tmp:
        root=pathlib.Path(tmp)
        env={"ASPNETCORE_ENVIRONMENT":"Development","Console__Db":str(root/"db.sqlite3"),
             "Console__KeyDirectory":str(root/"keys"),"Console__JobsEnabled":"false","Files__Root":str(root/"files")}
        for t,email in [("alpha","owner-a@example.test"),("beta","owner-b@example.test")]:
            run_app([DOTNET,str(DLL),"bootstrap",t,t,email],cwd=ROOT/"Server",env=env,input=PW+"\n",text=True,check=True)
        with socket.socket() as s:
            s.bind(("127.0.0.1",0));base=f"http://127.0.0.1:{s.getsockname()[1]}"
        with open(root/"server.log","w+") as log:
            proc=start_app([DOTNET,str(DLL)],cwd=ROOT/"Server",env={**env,"ASPNETCORE_URLS":base},stdout=log,stderr=log)
            try:
                for _ in range(100):
                    try:
                        if Client(base).call("/healthz")["status"]=="ok":break
                    except (OSError,ValueError,AssertionError):
                        if proc.poll() is not None:raise RuntimeError("server failed")
                        time.sleep(.1)
                else:raise RuntimeError("server not ready")
                ta="/api/t/alpha";tb="/api/t/beta"
                owner=Client(base);owner.login_owner("owner-a@example.test")
                other=Client(base);other.login_owner("owner-b@example.test")
                catalog=owner.call(ta+"/permission-catalog")
                assert any(x["key"]=="files:read" and x["kind"]=="role-grant" for x in catalog["permissions"])
                index={(x["method"],x["route"]):x for x in catalog["endpoints"]}
                assert index[("GET",ta.replace("/alpha","/{tenant}")+"/permission-catalog")]["classification"]=="explicit"
                assert index[("POST","/api/login")]["security"]=="anonymous"
                assert index[("POST","/webhooks/wechat-pay")]["security"]=="provider-signed"
                assert index[("GET","/api/t/{tenant}/files")]["frameworkAuth"]=="authorization-required"
                assert index[("GET","/api/t/{tenant}/files")]["permissions"]==["files:read"]
                assert not any("**unknown" in x["route"] for x in catalog["endpoints"])
                assert catalog["unclassifiedCount"]==sum(x["classification"]=="unclassified" for x in catalog["endpoints"])
                other.call(ta+"/permission-catalog",status=404)
                Client(base).call(ta+"/permission-catalog",status=401)
                west=owner.call(ta+"/departments","POST",{"name":"West","parent":""})["id"]
                child=owner.call(ta+"/departments","POST",{"name":"West child","parent":west})["id"]
                east=owner.call(ta+"/departments","POST",{"name":"East","parent":""})["id"]
                foreign=other.call(tb+"/departments","POST",{"name":"Foreign","parent":""})["id"]
                def role(name,grants,scope=None,depts=None,id=None,status=200):
                    """按给定授权与部门范围创建角色；提供标识时读取当前版本并更新角色。

                    Args:
                        name: 角色显示名称。
                        grants: 目标角色拥有的权限键集合。
                        scope: 角色的数据可见范围。
                        depts: 角色可见的部门标识集合。
                        id: 已有角色标识；省略时创建角色。
                        status: 操作预期的 HTTP 响应码。

                    Returns:
                        角色写入接口的响应。
                    """
                    data={"name":name,"grants":grants}
                    if scope is not None:data["dataScope"]=scope
                    if depts is not None:data["dataDepartmentIds"]=depts
                    if id is None:
                        return owner.call(ta+"/roles","POST",data,status)
                    row=next(x for x in owner.call(ta+"/roles")["items"] if x["id"]==id)
                    return owner.call(ta+"/roles/"+id,"PUT",{**data,"editVersion":row["editVersion"]},status)
                wide=role("Wide read",["files:read"],"all")["id"]
                own=role("Default own",["files:write","directory:read"])["id"] # omitted scope must not widen access
                all_write=role("Seeder",["files:write"],"all")["id"]
                role("Foreign custom",["files:read"],"custom",[foreign],status=400)
                def invite(name,dept,roles):
                    """创建部门成员邀请，为新账号建立测试会话并分配角色。

                    Args:
                        name: 用来构造受邀账号邮箱的本地部分。
                        dept: 受邀成员所属部门的标识。
                        roles: 分配给成员的角色标识列表。

                    Returns:
                        新成员的浏览器客户端和用户标识。
                    """
                    email=f"{name}@example.test"
                    path=owner.call(ta+"/invite","POST",{"email":email})["path"]
                    token=path.split("=",1)[1]
                    client=Client(base);client.refresh()
                    client.call("/api/invite/accept","POST",{"token":token,"password":PW})
                    client.refresh()
                    row=next(x for x in owner.call(ta+"/members")["items"] if x["name"]==email)
                    uid=row["id"]
                    owner.call(ta+"/members/"+uid,"PUT",{"active":True,"department":dept,"roleIds":roles,"editVersion":row["editVersion"]})
                    return client,uid
                alice,alice_id=invite("alice",west,[wide,own])
                bob,bob_id=invite("bob",child,[all_write])
                cathy,cathy_id=invite("cathy",east,[all_write])
                an=alice.upload(ta,"alice.txt")["id"]
                bn=bob.upload(ta,"bob.txt")["id"]
                cn=cathy.upload(ta,"cathy.txt")["id"]
                foreign_id=other.upload(tb,"foreign.txt")["id"]
                alice.call(tb+"/files",status=404)
                alice.call(ta+"/permission-catalog",status=403)
                def files(who):
                    """按指定浏览器可见的文件列表构建标识索引。

                    Args:
                        who: 查询可见文件所用的浏览器会话。

                    Returns:
                        从文件标识到文件记录的字典。
                    """
                    return {x["id"]:x for x in who.call(ta+"/files")["items"]}
                assert set(files(alice))=={an,bn,cn}
                assert files(alice)[an]["canDelete"] and not files(alice)[bn]["canDelete"]
                assert not alice.call(ta+"/files")["usageIsScoped"]
                assert {x["id"] for x in alice.call(ta+"/directory/members")["items"]}=={alice_id}
                alice.call(ta+"/files/"+bn,"DELETE",status=404)
                alice.call(ta+"/files/"+foreign_id+"/download",status=404)
                role("Custom read",["files:read"],"custom",[child],id=wide)
                assert set(files(alice))=={an,bn}
                assert alice.call(ta+"/files")["usageIsScoped"]
                assert "bob.txt" in alice.call(ta+"/files/"+bn+"/download").decode()
                alice.call(ta+"/files/"+cn+"/download",status=404)
                preview=owner.call(ta+"/permissions/"+alice_id)["dataScopes"]
                assert preview["files"]["read"]["mode"]=="union" and preview["files"]["write"]["mode"]=="own"
                # A broad read role must not widen writes. After assigning subtree writes, child visibility extends to deletion.
                role("Department",["files:write","directory:read"],"department",id=own)
                assert {x["id"] for x in alice.call(ta+"/directory/members")["items"]}=={alice_id}
                alice.call(ta+"/files/"+bn,"DELETE",status=404)
                role("Subtree",["files:write","directory:read"],"subtree",id=own)
                assert {x["id"] for x in alice.call(ta+"/directory/members")["items"]}=={alice_id,bob_id}
                assert files(alice)[bn]["canDelete"]
                alice.call(ta+"/files/"+bn,"DELETE",status=204)
                alice.call(ta+"/files/"+cn,"DELETE",status=404)
                # A custom department that excludes the actor should not authorize creation into the actor’s department.
                role("Custom write",["files:write","directory:read"],"custom",[east],id=own)
                assert not alice.call(ta+"/files")["canUpload"]
                alice.upload(ta,"outside.txt",status=403)
                assert {x["id"] for x in alice.call(ta+"/directory/members")["items"]}=={cathy_id}
                assert alice.call(ta+"/directory/members?department="+west)["items"]==[]
                assert alice.call(ta+"/files/"+cn+"/download")==b"cathy.txt"
                print("PASS: HTTP catalog role/anonymous/tenant checks; own/same/subtree/custom/all scopes; preview and independent read/write; file create/list/read/delete across tenant.")
            except BaseException:
                log.seek(0);print(log.read()[-9000:]);raise
            finally:
                proc.terminate()
                try:proc.wait(timeout=8)
                except subprocess.TimeoutExpired:proc.kill();proc.wait()
if __name__=="__main__":run()
