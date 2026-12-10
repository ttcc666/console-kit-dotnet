# 通过真实 HTTP 请求核对文件生命周期、租户权限和表格传输行为。
"""Real HTTP checks for file storage, dictionary IO, tenant RBAC, and offline PDF."""
import pathlib as _pathlib, sys as _sys
_sys.path.insert(0,str(_pathlib.Path(__file__).resolve().parents[4]/"tests"))
from test_appsettings import run_app, start_app
from contextlib import closing
import sqlite3
import base64, hmac, http.cookiejar, io, json, os, pathlib, secrets, socket, subprocess, tempfile, time, urllib.error, urllib.request, zipfile

ROOT=pathlib.Path(__file__).resolve().parents[4]
import argparse
_test_args=argparse.ArgumentParser()
_test_args.add_argument("--pdf-executable")
pdf_executable=_test_args.parse_args().pdf_executable
DOTNET=os.getenv("DOTNET","dotnet")
DLL=ROOT/"Server/bin/Debug/net10.0/Server.dll"
PASSWORD="Files-test-Only!84"

def otp(secret):
    """根据 Base32 密钥和当前 30 秒时间窗口计算 TOTP。

    Args:
        secret: 验证器注册时取得的 Base32 密钥。

    Returns:
        保留前导零的六位验证码字符串。
    """
    digest=hmac.digest(base64.b32decode(secret,casefold=True),(int(time.time())//30).to_bytes(8,"big"),"sha1")
    offset=digest[-1]&15
    return f"{(int.from_bytes(digest[offset:offset+4],'big')&0x7fffffff)%1000000:06d}"

class Browser:
    def __init__(self,base):
        """为单个测试浏览器创建独立的 Cookie 会话，并初始化请求所需的 CSRF 状态。

        Args:
            base: 测试服务的基础 URL。
        """
        self.base=base
        self.csrf=None
        self.opener=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    def request(self,path,method="GET",body=None,status=200,content_type=None,csrf=True,raw=False):
        """通过保存 Cookie 的客户端发送请求，按状态码及原始响应选项处理结果。

        Args:
            path: 相对于测试服务根地址的请求路径。
            method: 请求使用的 HTTP 方法。
            body: 请求正文；省略时不发送业务数据。
            status: 操作预期的 HTTP 响应码。
            content_type: 指定请求正文的媒体类型。
            csrf: 是否随请求发送当前会话的 CSRF 令牌。
            raw: 是否同时返回未经解码的正文与响应头。

        Returns:
            原始模式返回正文与响应头；其他模式返回解码后的 JSON 或正文字节。

        Raises:
            AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
        """
        headers={}
        if method!="GET" and csrf and self.csrf:
            headers["X-CSRF-TOKEN"]=self.csrf
        if body is not None:
            headers["Content-Type"]=content_type or "application/json"
            if not isinstance(body,bytes):
                body=json.dumps(body).encode()
        req=urllib.request.Request(self.base+path,method=method,headers=headers,data=body)
        try:
            res=self.opener.open(req,timeout=22)
        except urllib.error.HTTPError as e:
            res=e
        with res:
            content=res.read()
            assert res.status==status,(path,method,res.status,content[:250])
            if raw:
                return content,res.headers
            return json.loads(content) if content and "application/json" in res.headers.get("Content-Type","") else content
    def refresh(self):
        """从 /api/csrf 读取当前会话令牌，供后续写请求使用。"""
        self.csrf=self.request("/api/csrf")["token"]
    def login(self,email,owner=True):
        """用测试账号登录；所有者流程还会注册并确认验证器。

        Args:
            email: 参与测试的账号邮箱。
            owner: 是否在登录后注册并确认 MFA。
        """
        self.refresh()
        self.request("/api/login","POST",{"email":email,"password":PASSWORD},status=204)
        self.refresh()
        if owner:
            setup=self.request("/api/security/enroll/start","POST",{"password":PASSWORD})
            self.request("/api/security/enroll/confirm","POST",{"code":otp(setup["secret"])})
            self.refresh()
    def upload(self,path,name,payload,status=200,provider=None,csrf=True):
        """构造 multipart 文件上传，可指定存储提供程序和是否发送 CSRF 令牌。

        Args:
            path: 相对于测试服务根地址的请求路径。
            name: 上传表单使用的文件名。
            payload: 要发送的请求正文。
            status: 操作预期的 HTTP 响应码。
            provider: 要在上传表单中指定的存储提供程序。
            csrf: 是否随请求发送当前会话的 CSRF 令牌。

        Returns:
            上传接口的响应正文。
        """
        boundary="consolekit-"+secrets.token_hex(8)
        text=f"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"{name}\"\r\nContent-Type: application/octet-stream\r\n\r\n".encode()
        extra=f"\r\n--{boundary}\r\nContent-Disposition: form-data; name=\"provider\"\r\n\r\n{provider}".encode() if provider else b""
        body=text+payload+extra+f"\r\n--{boundary}--\r\n".encode()
        return self.request(path,"POST",body,status,f"multipart/form-data; boundary={boundary}",csrf=csrf)

if not DLL.is_file():
    raise SystemExit("Build Server before running the file smoke test.")
with tempfile.TemporaryDirectory() as directory:
    d=pathlib.Path(directory)
    env={"ASPNETCORE_ENVIRONMENT":"Development","Console__Db":str(d/"app.sqlite3"),
         "Console__KeyDirectory":str(d/"keys"),"Console__JobsEnabled":"false","Files__Root":str(d/"files"),
         "Files__MaxFileBytes":"10","Files__QuotaBytes":"12"}
    if pdf_executable: env["Files__PdfExecutable"]=pdf_executable
    env.pop("ConnectionStrings__Postgres",None)
    for tenant,email in [("alpha","owner-a@example.test"),("beta","owner-b@example.test")]:
        run_app([DOTNET,str(DLL),"bootstrap",tenant,tenant,email],env=env,cwd=ROOT/"Server",
                       input=PASSWORD+"\n",text=True,check=True)
    with socket.socket() as s:
        s.bind(("127.0.0.1",0)); url=f"http://127.0.0.1:{s.getsockname()[1]}"
    with open(d/"server.log","w+") as log:
        proc=start_app([DOTNET,str(DLL)],env={**env,"ASPNETCORE_URLS":url},cwd=ROOT/"Server",stdout=log,stderr=log)
        try:
            a=Browser(url)
            for _ in range(100):
                try:
                    if a.request("/healthz")["status"]=="ok":break
                except (OSError,AssertionError,urllib.error.URLError):
                    if proc.poll() is not None:raise RuntimeError("server failed")
                    time.sleep(.1)
            else:raise RuntimeError("server not ready")
            a.login("owner-a@example.test")
            b=Browser(url);b.login("owner-b@example.test")
            ta="/api/t/alpha";tb="/api/t/beta"
            assert a.request(ta+"/files")["providers"]==["local"]
            a.upload(ta+"/files","test.txt",b"x",status=400,csrf=False)
            a.upload(ta+"/files","test.txt",b"x",status=400,provider="unsupported")
            # Drive the finalization error path with each durable state visible to compensation.
            with closing(sqlite3.connect(d/"app.sqlite3")) as db, db:
                db.execute("""CREATE TRIGGER ready_before_finalize AFTER INSERT ON file_assets WHEN NEW.name='already-ready.txt'
                              BEGIN UPDATE file_assets SET state='ready' WHERE t=NEW.t AND id=NEW.id; END""")
                db.execute("""CREATE TRIGGER reject_finalize BEFORE UPDATE OF state ON file_assets
                              WHEN NEW.name='rejected.txt' AND NEW.state='ready' BEGIN SELECT RAISE(ABORT,'finalize failed'); END""")
            accepted=a.upload(ta+"/files","already-ready.txt",b"ok",status=201)
            recovered_path=ta+"/files/"+accepted["id"]
            assert a.request(recovered_path+"/download",raw=True)[0]==b"ok"
            a.request(recovered_path,"DELETE",status=204)
            a.upload(ta+"/files","rejected.txt",b"no",status=503)
            assert a.request(ta+"/files")["usageBytes"]==0
            assert not any(p.is_file() for p in (d/"files"/"alpha").glob("*"))
            uploaded=a.upload(ta+"/files","../../report.txt",b"12345678",status=201)
            assert uploaded["name"]=="report.txt" and uploaded["size"]==8
            file_path=ta+"/files/"+uploaded["id"]
            raw,headers=a.request(file_path+"/download",raw=True)
            assert raw==b"12345678" and "attachment" in headers["Content-Disposition"]
            assert a.request(ta+"/files")["usageBytes"]==8
            b.request(tb+"/files/"+uploaded["id"]+"/download",status=404)
            b.request(tb+"/files/"+uploaded["id"],"DELETE",status=404)
            b.request(ta+"/files",status=404)
            a.upload(ta+"/files","big.txt",b"12345678",status=413)
            token=a.request(ta+"/invite","POST",{"email":"reader@example.test"})["path"].split("=",1)[1]
            reader=Browser(url);reader.refresh()
            reader.request("/api/invite/accept","POST",{"token":token,"password":PASSWORD});reader.refresh()
            reader.request(ta+"/files",status=403)
            member=next(x for x in a.request(ta+"/members")["items"] if x["name"]=="reader@example.test")
            role=a.request(ta+"/roles","POST",{"name":"文档查看者","grants":["files:read"],"dataScope":"all"})["id"]
            a.request(ta+"/members/"+member["id"],"PUT",{"active":True,"roleIds":[role],"editVersion":member["editVersion"]})
            assert reader.request(file_path+"/download")==b"12345678"
            reader.request(file_path,"DELETE",status=403)
            reader.upload(ta+"/files","forbidden.txt",b"x",status=403)
            a.request(file_path,"DELETE",status=204)
            a.request(file_path+"/download",status=404)
            assert a.request(ta+"/files")["usageBytes"]==0
            assert not list((d/"files").rglob(uploaded["id"]))
            data='Group,Key,Label,Active\norder,review,"待审, 复核",true\norder,formula,=SUM(1),false\n'.encode()
            preview=a.upload(ta+"/transfers/dictionary/preview","d.csv",data)
            assert preview["create"]==2 and preview["update"]==0
            assert not a.request(ta+"/dictionary")["items"]
            a.request(ta+"/transfers/batches/"+preview["id"]+"/commit","POST")
            assert len(a.request(ta+"/dictionary")["items"])==2
            csv,_=a.request(ta+"/transfers/dictionary/export/csv",raw=True)
            assert b"'=SUM(1)" in csv
            xlsx,_=a.request(ta+"/transfers/dictionary/export/xlsx",raw=True)
            with zipfile.ZipFile(io.BytesIO(xlsx)) as package:
                xml=b"".join(package.read(n) for n in package.namelist() if n.startswith("xl/worksheets/"))
                assert b"<f" not in xml and b"SUM(1)" in xml
            check=b.upload(tb+"/transfers/dictionary/preview","d.xlsx",xlsx)
            assert check["create"]==2 and check["update"]==0
            b.request(tb+"/transfers/batches/"+check["id"]+"/commit","POST")
            xlsxbad=io.BytesIO()
            with zipfile.ZipFile(io.BytesIO(xlsx)) as source,zipfile.ZipFile(xlsxbad,"w",compression=zipfile.ZIP_DEFLATED) as modified:
                for n in source.namelist():
                    contents=source.read(n)
                    if n.startswith("xl/worksheets/") and n.endswith(".xml"):
                        contents=contents.replace(b"</row>",b'<c r="Z1"><f>1+1</f></c></row>',1)
                    modified.writestr(n,contents)
            invalid=b.upload(tb+"/transfers/dictionary/preview","formula.xlsx",xlsxbad.getvalue())
            assert invalid["status"]=="invalid" and invalid["errorCount"]>0
            pdf_path=ta+"/reports/dictionary.pdf"
            if pdf_executable:
                pdf,headers=a.request(pdf_path,raw=True)
                assert pdf.startswith(b"%PDF-") and "application/pdf" in headers["Content-Type"]
                try:
                    rendered=run_app(["pdftotext","-","-"],input=pdf,capture_output=True,check=True).stdout.decode()
                    assert "待审" in rendered and "review" in rendered
                except FileNotFoundError:
                    pass
            else:
                a.request(pdf_path,status=503)
            b.request(ta+"/reports/dictionary.pdf",status=404)
            print("PASS real HTTP: local file lifecycle/size quota/tenant RBAC; CSV preview/commit and formula protection; Magicodes XLSX roundtrip and formula refusal; " +
                  ("rendered PDF with controlled XHTML via WeasyPrint." if pdf_executable else "unconfigured PDF fails closed."))
        except BaseException:
            log.seek(0);print(log.read()[-6000:]);raise
        finally:
            proc.terminate()
            try: proc.wait(timeout=8)
            except subprocess.TimeoutExpired: proc.kill();proc.wait()
