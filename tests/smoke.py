# 从登录和 MFA 开始执行冒烟流程，核对控制台主要入口。
"""Real HTTP integration smoke test. Creates throwaway tenants only."""
from contextlib import closing
from test_appsettings import run_app, start_app
import re
import base64, hashlib, hmac, struct, http.cookiejar, json, os, pathlib, socket, sqlite3, subprocess, sys, tempfile, time, urllib.error, urllib.request

root=pathlib.Path(__file__).resolve().parents[1]
dotnet=os.getenv('DOTNET','dotnet')
pw='Smoke-Test-Only!867'
class Browser:
    def __init__(self,base):
        """为单个测试浏览器创建独立的 Cookie 会话，并初始化请求所需的 CSRF 状态。

        Args:
            base: 测试服务的基础 URL。
        """
        self.base=base
        self.client=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        self.token=''
    def req(self,path,method='GET',body=None,csrf=True,expect=200):
        """通过当前浏览器发送冒烟测试请求，核对状态并根据内容类型解码。

        Args:
            path: 相对于测试服务根地址的请求路径。
            method: 请求使用的 HTTP 方法。
            body: 请求正文；省略时不发送业务数据。
            csrf: 是否随请求发送当前会话的 CSRF 令牌。
            expect: 预期的 HTTP 响应码。

        Returns:
            已解析的 JSON，或非 JSON 响应文本。

        Raises:
            AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
        """
        edit=re.fullmatch(r"(/api/t/[^/]+/(?:members|roles|departments|config|dictionary|jobs))/([^/]+)",path)
        if method=="PUT" and edit and csrf and isinstance(body,dict) and "editVersion" not in body:
            row=next((r for r in self.req(edit[1])["items"] if r["id"]==edit[2]),None)
            if row is not None:
                body={**body,"editVersion":row["editVersion"]}
        headers={'X-CSRF-TOKEN':self.token} if method!='GET' and csrf else {}
        if body is not None: headers['Content-Type']='application/json'
        req=urllib.request.Request(self.base+path,method=method,headers=headers,data=None if body is None else json.dumps(body).encode())
        try: res=self.client.open(req,timeout=10)
        except urllib.error.HTTPError as e: res=e
        with res:
            raw=res.read().decode()
            assert res.status==expect,(method,path,expect,res.status,raw)
            return json.loads(raw) if raw and 'application/json' in res.headers.get('Content-Type','') else raw
    def refresh(self):
        """从 /api/csrf 读取当前会话令牌，供后续写请求使用。"""
        self.token=self.req('/api/csrf')['token']
    def signin(self,email):
        """使用测试密码登录指定邮箱，并刷新登录后的 CSRF 令牌。

        Args:
            email: 参与测试的账号邮箱。
        """
        self.refresh()
        self.req('/api/login','POST',{'email':email,'password':pw},expect=204)
        self.refresh()

def otp(secret):
    """根据 Base32 密钥和当前 30 秒时间窗口计算 TOTP。

    Args:
        secret: 验证器注册时取得的 Base32 密钥。

    Returns:
        保留前导零的六位验证码字符串。
    """
    key=base64.b32decode(secret+'='*((8-len(secret)%8)%8))
    counter=struct.pack('>Q',int(time.time())//30)
    result=hmac.digest(key,counter,'sha1')
    offset=result[-1]&15
    return str((int.from_bytes(result[offset:offset+4],'big')&0x7fffffff)%1000000).zfill(6)

def enroll(browser):
    """注册当前浏览器的验证器，用当期验证码完成确认。

    Args:
        browser: 已建立 Cookie 会话的测试客户端。

    Returns:
        服务端生成的恢复码集合。
    """
    setup=browser.req('/api/security/enroll/start','POST',{'password':pw})
    codes=browser.req('/api/security/enroll/confirm','POST',{'code':otp(setup['secret'])})['recoveryCodes']
    browser.refresh()
    assert browser.req('/api/security/status')['verified']
    return codes

def free_port():
    """在回环接口绑定临时端口，取得端口号后关闭套接字。

    Returns:
        操作系统分配的端口号。
    """
    with socket.socket() as s:
        s.bind(('127.0.0.1',0));return s.getsockname()[1]

with tempfile.TemporaryDirectory() as temporary:
    d=pathlib.Path(temporary)
    env={'ASPNETCORE_ENVIRONMENT':'Development','Console__Db':str(d/'data.sqlite3'),'Console__KeyDirectory':str(d/'keys'),'Console__JobPollSeconds':'1'}
    dll=root/'Server/bin/Debug/net10.0/Server.dll'
    def cmd(*args,**kwargs):
        """在冒烟测试实例的配置下运行 Server.dll 命令并等待成功结束。

        Args:
            *args: 依次传给服务端命令的参数。
            **kwargs: 传给子进程启动器的关键字参数。

        Returns:
            已完成的子进程结果。
        """
        return run_app([dotnet,str(dll),*args],cwd=root/'Server',env=env,check=True,text=True,**kwargs)
    for slug,email in [('alpha','a@example.test'),('beta','b@example.test')]:
        cmd('bootstrap',slug,slug,email,input=pw+'\n')
    cmd('platform-admin','a@example.test')
    port=free_port();env['ASPNETCORE_URLS']=f'http://127.0.0.1:{port}'
    base=env['ASPNETCORE_URLS']
    with open(d/'server.log','w+') as log:
        proc=start_app([dotnet,str(dll)],cwd=root/'Server',env=env,stdout=log,stderr=log)
        try:
            for _ in range(70):
                try:
                    if Browser(base).req('/healthz')['status']=='ok':break
                except (OSError,AssertionError,urllib.error.URLError):time.sleep(.15)
            else:raise RuntimeError('server failed to start')
            a=Browser(base);b=Browser(base)
            assert 'Console Kit' in a.req('/')
            a.req('/api/me',expect=401)
            a.signin('a@example.test');b.signin('b@example.test')
            a.req('/api/t/alpha/context',expect=428)
            assert not a.req('/api/me')['tenants']
            a_codes=enroll(a);enroll(b)
            assert a.req('/api/security/status')['platformAdmin']
            assert not b.req('/api/security/status')['platformAdmin']
            b.req('/api/platform/tenants',expect=403)
            b.req('/api/operations/monitor',expect=403)
            monitor=a.req('/api/operations/monitor')
            assert monitor['process']['pid']>0 and monitor['scheduler']['engine']=='sundial'
            assert monitor['host']['logicalProcessors']>0 and monitor['sampledAt']

            p='/api/t/alpha'
            a.req('/api/t/beta/context',expect=404)
            a.req(p+'/config','POST',{'name':'site','value':'test'},csrf=False,expect=400)
            role=a.req(p+'/roles','POST',{'name':'仅查配置','grants':['config:read']})['id']
            foreign=b.req('/api/t/beta/roles','POST',{'name':'乙角色','grants':['config:write']})['id']
            dept=a.req(p+'/departments','POST',{'name':'运维','parent':''})['id']
            a.req(p+'/departments/'+dept,'PUT',{'name':'运维','parent':dept},expect=400)
            v=a.req(p+'/config','POST',{'name':'site','value':'zh-CN'})['id']
            b.req('/api/t/beta/config/'+v,'PUT',{'name':'site','value':'wrong'},expect=404)
            history=p+'/config/'+v+'/history'
            assert a.req(history)['currentVersion']==1
            a.req(p+'/config/'+v,'PUT',{'name':'site','value':'en-US'})
            assert a.req(history)['items'][0]['value']=='en-US'
            b.req('/api/t/beta/config/'+v+'/history',expect=404)
            a.req(history+'/1/rollback','POST',{'expectedVersion':1},expect=412)
            assert a.req(history+'/1/rollback','POST',{'expectedVersion':2})['version']==3
            assert a.req(history)['items'][0]['value']=='zh-CN' 
            a.req(p+'/dictionary','POST',{'name':'green','group':'states','label':'绿色','active':True})
            tree=a.req(p+'/menu-tree?manage=true')
            assert any(node['routeKey']=='config' for node in tree['items'])
            invite=a.req(p+"/invite","POST",{"email":"reader@example.test"})["path"].split("=",1)[1]
            reader=Browser(base);reader.refresh()
            reader.req('/api/invite/accept','POST',{'token':invite,'password':pw})
            reader.refresh()
            reader.req('/api/invite/accept','POST',{'token':invite,'password':pw},expect=400)
            reader.req(p+'/config',expect=403)
            reader.req(p+'/invitations',expect=403)
            uid=next(x['id'] for x in a.req(p+'/members')['items'] if x['name']=='reader@example.test')
            a.req(p+'/members/'+uid,'PUT',{'active':True,'department':dept,'roleIds':[foreign]},expect=400)
            a.req(p+'/members/'+uid,'PUT',{'active':True,'department':dept,'roleIds':[role]})
            assert reader.req(p+'/config')['items'][0]['id']==v
            assert reader.req(history)['currentVersion']==3
            reader.req(history+'/1/rollback','POST',{'expectedVersion':3},expect=403)
            inspector=a.req(p+'/permissions/'+uid)
            conf=next(x for x in inspector['modules'] if x['key']=='config')
            assert conf['read'] and not conf['write'] and conf['readSources']==['仅查配置']
            reader.req(p+'/permissions/'+uid,expect=403)
            b.req('/api/t/beta/permissions/'+uid,expect=404)
            reader.req(p+'/config','POST',{'name':'no','value':'no'},expect=403)
            a.req(p+'/roles/'+role,'PUT',{'name':'撤权','grants':[]})
            reader.req(p+'/config',expect=403)
            a.req(p+'/delivery','POST',{'title':'Hello','body':'通知正文','audience':'user','target':uid},expect=202)
            for _ in range(22):
                items=reader.req(p+'/inbox')['items']
                if items:break
                time.sleep(1)
            assert len(items)==1
            a.req(p+'/inbox/'+items[0]['id']+'/read','POST',expect=404)
            reader.req(p+'/inbox/'+items[0]['id']+'/read','POST',expect=204)
            assert reader.req(p+'/inbox')['items'][0]['seen']==1
            reset='a1'*32
            with closing(sqlite3.connect(d/'data.sqlite3')) as c, c:
                c.execute("insert into tokens(digest,kind,email,u,expires) values(?,'reset',?,?,?)",
                         (hashlib.sha256(reset.encode()).hexdigest().upper(),'reader@example.test',uid,int(time.time())+60))
            reader.req('/api/reset/confirm','POST',{'token':reset,'password':pw},expect=204)
            reader.refresh()
            reader.req('/api/reset/confirm','POST',{'token':reset,'password':pw},expect=400)
            reader.req('/api/me',expect=401)
            reader.signin('reader@example.test')
            job=a.req(p+'/jobs','POST',{'name':'Once','recipient':uid,'body':'定时通知','minutes':1,'enabled':True})['id']
            with closing(sqlite3.connect(d/'data.sqlite3')) as c, c: c.execute("update jobs set due=0 where id=?",(job,))
            for _ in range(22):
                if any(x['name']=='Once' for x in reader.req(p+'/inbox')['items']):break
                time.sleep(1)
            else:raise AssertionError('worker did not deliver scheduled inbox notification')
            assert any(x['name']=='job.delivered' for x in a.req(p+'/audit/events')['items'])
            diffs=a.req(p+'/audit/events?action=roles.update')['items']
            assert diffs and any('config:read' in str(x.get('before') or x.get('before_json')) for x in diffs)
            a.req(p+'/jobs/'+job+'/runs')
            a.req(p+'/members/'+uid,'PUT',{'active':False,'department':dept,'roleIds':[role]})
            accepted=a.req(p+'/jobs/'+job+'/run','POST',expect=202)
            assert accepted['status']=='queued'
            def await_run(run_id,wanted):
                """轮询作业运行记录直到目标运行进入预期状态。

                Args:
                    run_id: 要跟踪的作业运行标识。
                    wanted: 运行记录预期达到的状态。

                Returns:
                    匹配运行标识和预期状态的记录。

                Raises:
                    AssertionError: 轮询结束后目标运行仍未达到预期状态。
                """
                for _ in range(20):
                    row=next((x for x in a.req(p+'/jobs/'+job+'/runs')['items'] if x['id']==run_id),{})
                    if row.get('status')==wanted:return row
                    time.sleep(.5)
                raise AssertionError((wanted,row))
            assert await_run(accepted['id'],'failed')['error']
            assert any(x['name']=='定时任务执行失败' for x in a.req(p+'/inbox')['items'])
            a.req(p+'/members/'+uid,'PUT',{'active':True,'department':dept,'roleIds':[role]})
            retried=a.req(p+'/jobs/'+job+'/runs/'+accepted['id']+'/retry','POST',expect=202)
            await_run(retried['id'],'succeeded')
            a.req(p+'/jobs/'+job+'/runs/'+accepted['id']+'/retry','POST',expect=409)
            a.req(p+'/ownership','POST',{'memberId':uid},expect=400)
            reader_codes=enroll(reader)
            ownership=a.req(p+'/ownership')
            assert any(x['id']==uid and x['enrolled'] for x in ownership['items'])
            result=a.req('/api/platform/tenants','POST',{'slug':'gamma','name':'Gamma','ownerEmail':'reader@example.test'},expect=201)
            assert any(x['id']=='gamma' for x in reader.req('/api/me')['tenants'])
            a.req('/api/platform/tenants/gamma','PUT',{'name':'Gamma paused','active':False},expect=204)
            reader.req('/api/t/gamma/context',expect=404)
            a.req(p+'/ownership','POST',{'memberId':uid},expect=204)
            assert reader.req(p+'/context')['owner'] is True
            assert a.req(p+'/context')['owner'] is False
            another=Browser(base);another.signin('a@example.test')
            another.req('/api/security/verify','POST',{'code':a_codes[0]},expect=204)
            another.refresh()
            another.req('/api/me')
            another.req('/api/security/verify','POST',{'code':a_codes[0]},expect=400)
            other_sid=next(s['id'] for s in a.req('/api/security/sessions')['items'] if not s['current'])
            b.req('/api/security/sessions/'+other_sid,'DELETE',expect=404)
            a.req('/api/security/sessions/'+other_sid,'DELETE',expect=204)
            another.req('/api/me',expect=401)
            assert len(a.req('/api/security/sessions')['items'])==1
            a.req('/api/revoke','POST',expect=204)
            another.req('/api/me',expect=401)
            cmd('backup',str(d/'backup.sqlite3'))
            with closing(sqlite3.connect(d/'backup.sqlite3')) as c, c:
                assert c.execute('PRAGMA integrity_check').fetchone()==('ok',)
                assert c.execute('SELECT count(*) FROM auth_sessions').fetchone()==(0,)
                assert c.execute('SELECT count(*) FROM tenants').fetchone()==(3,)
                assert c.execute("SELECT count(*) FROM inbox WHERE title='Once'").fetchone()==(2,)
            print('PASS: static entry, login, CSRF, tenant isolation, foreign role rejection, immediate RBAC change, invite, password reset confirmation, org, menus, dictionary, inbox, scheduled worker, audit, permission preview, MFA, platform pause, ownership transfer, targeted session revocation, invite revocation, config rollback, backup.')
        except BaseException:
            log.seek(0);print(log.read()[-8500:],file=sys.stderr);raise
        finally:
            proc.terminate()
            try:proc.wait(timeout=8)
            except subprocess.TimeoutExpired:proc.kill();proc.wait()
