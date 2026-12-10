// 在 Chromium 中走真实页面流程，检查用户操作与服务端响应能否衔接。
// Run against a disposable, Development ASP.NET instance serving the built Web assets.
// Bootstrap a fresh administrator first. Usage:
// CONSOLE_UI_URL=http://127.0.0.1:PORT CONSOLE_UI_EMAIL=owner@example.test \
// CONSOLE_UI_PASSWORD='disposable password' CONSOLE_UI_TENANT='Test Tenant' node Web/verify-chromium.mjs
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {createHmac} from 'node:crypto';
import {mkdtemp,readFile,rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';

const {CONSOLE_UI_URL:url,CONSOLE_UI_EMAIL:email,CONSOLE_UI_PASSWORD:password,CONSOLE_UI_TENANT:tenant,CONSOLE_UI_SECOND_TENANT:secondTenant,CONSOLE_UI_TEST_MEMBER:fixtureMember}=process.env;
assert(url&&email&&password&&tenant,'Supply the local disposable UI fixture URL, account, password, and tenant name.');
assert(['127.0.0.1','localhost','[::1]'].includes(new URL(url).hostname),'Only a loopback HTTP test fixture is allowed.');
const cache=await mkdtemp(join(tmpdir(),'ck-chromium-'));
const chromium=spawn(process.env.CHROMIUM||'chromium',['--headless','--no-sandbox','--disable-dev-shm-usage','--disable-gpu','--no-first-run','--window-size=1280,900','--remote-debugging-port=0','--user-data-dir='+cache,'about:blank'],{stdio:'ignore'});
/**
 * 等待指定毫秒数，再恢复浏览器验收流程。
 * @param ms - 延迟毫秒数。
 * @returns 定时器到期后完成的 Promise。
 */
const delay=ms=>new Promise(resolve=>setTimeout(resolve,ms));
let ws;
try{
  const endpoint=await until(async()=>{try{return (await readFile(join(cache,'DevToolsActivePort'),'utf8')).split('\n')[0];}catch{return null;}},'Chromium starts');
  const [target]=await (await fetch(`http://127.0.0.1:${endpoint}/json/list`)).json();
  ws=new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve,reject)=>{ws.addEventListener('open',resolve,{once:true});ws.addEventListener('error',reject,{once:true});});
  let next=0;const pending=new Map(),uncaught=[],requests=[];
  ws.addEventListener('message',event=>{
    const response=JSON.parse(event.data);
    if(response.method==='Runtime.exceptionThrown')uncaught.push(response.params.exceptionDetails.text);
    if(response.method==='Network.requestWillBeSent'){
      const u=new URL(response.params.request.url);
      if(u.origin===new URL(url).origin&&u.pathname.startsWith('/api/'))requests.push(u.pathname+u.search);
    }
    if(!response.id)return;
    const pair=pending.get(response.id);if(!pair)return;pending.delete(response.id);
    response.error?pair.reject(Error(response.error.message)):pair.resolve(response.result);
  });
  /**
   * 为一条 Chrome DevTools Protocol 命令分配序号，通过 WebSocket 发送并按序号关联响应。
   * @param method - Chrome DevTools Protocol 方法名。
   * @param params - CDP 命令的命名参数，默认 {}。
   * @returns 浏览器返回的命令结果 Promise。
   */
  const cdp=(method,params={})=>new Promise((resolve,reject)=>{const id=++next;pending.set(id,{resolve,reject});ws.send(JSON.stringify({id,method,params}));});
  /**
   * 在当前页面运行表达式并等待其 Promise，以值的形式读取结果。
   * @param source - 交给浏览器求值的 JavaScript 表达式。
   * @returns 页面计算出的可序列化值。
   * @throws 页面表达式异常或 CDP 调用失败时拒绝。
   */
  const js=async(source)=>{
    const {result,exceptionDetails}=await cdp('Runtime.evaluate',{expression:source,returnByValue:true,awaitPromise:true});
    if(exceptionDetails)throw Error(exceptionDetails.exception?.description||exceptionDetails.text);
    return result.value;
  };
  const str=JSON.stringify;
  /**
   * 从浏览器资源性能记录提取实际加载过的 feature 分块 URL。
   * @returns 功能分块 URL 列表的 Promise。
   */
  const chunks=async()=>js("performance.getEntriesByType('resource').map(x=>x.name).filter(n=>n.includes('/assets/feature-'))");
  /**
   * 检查资源记录是否包含给定功能的打包分块。
   * @param feature - 要定位的功能模块名。
   * @returns 对应分块已加载时解析为 true。
   */
  const loaded=async feature=>(await chunks()).some(n=>n.includes('/feature-'+feature+'-'));

  /**
   * 重复在页面上下文求值，直到条件为真或等待超时。
   * @param condition - 每次轮询都在页面中求值的表达式。
   * @param label - 界面显示或验收使用的标签文本。
   * @returns 首次满足条件的值。
   * @throws 超时时抛出含检查标签的 Error。
   */
  const wait=(condition,label)=>until(()=>js(condition),label);
  /**
   * 在限定 DOM 范围内找到指定文本的可见可用项，聚焦并点击。
   * @param text - 要匹配或转义的文字。
   * @param root - 用于限定查找范围的页面表达式，默认 'document'。
   * @returns 成功点击后完成的等待结果。
   */
  const click=async(text,root='document')=>wait(`(()=>{const item=[...(${root}||document).querySelectorAll('button,a,[role=menuitem]')].find(x=>!x.disabled&&x.offsetHeight&&x.textContent.trim()===${str(text)});if(!item)return false;item.focus();item.click();return true;})()`,text);
  /**
   * 使用原生值 setter 填写匹配的输入控件，并派发页面监听的事件。
   * @param selector - 目标输入控件的 CSS 选择器。
   * @param value - 要写入目标控件的文本。
   * @returns 填写成功后的等待结果。
   */
  const fill=async(selector,value)=>wait(`(()=>{const item=document.querySelector(${str(selector)});if(!item)return false;const proto=item instanceof HTMLTextAreaElement?HTMLTextAreaElement.prototype:HTMLInputElement.prototype;Object.getOwnPropertyDescriptor(proto,'value').set.call(item,${str(value)});item.dispatchEvent(new Event('input',{bubbles:true}));item.dispatchEvent(new Event('change',{bubbles:true}));return true;})()`,selector);
  /**
   * 等待页面正文包含目标文本，以确认异步界面已经更新。
   * @param content - 等待出现在页面正文中的文本。
   * @returns 文本出现后的等待结果。
   */
  const text=content=>wait(`document.body?.innerText.includes(${str(content)})`,content);
  async function rowAction(row, label) {
    await wait(`(()=>{const b=(${row})?.querySelector('button[aria-haspopup=menu]');if(!b)return false;b.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true,button:0,pointerType:'mouse'}));return true;})()`,'open row actions');
    await click(label,"document.querySelector('[role=menu]')");
  }
  const dialog='document.querySelector(\'[role="dialog"]\')';
  /**
   * 从指定记录位置起按路径统计请求，忽略查询串。
   * @param path - API 的站内相对路径。
   * @param from - 起始请求索引，之前的记录不计入，默认 0。
   * @returns 匹配的请求数。
   */
  const count=(path,from=0)=>requests.slice(from).filter(p=>p.split('?')[0]===path).length;
  await cdp('Network.enable');await cdp('Page.enable');await cdp('Runtime.enable');await cdp('Page.navigate',{url});
  await fill('input[autocomplete=username]',email);
  assert.deepEqual(await chunks(),[],'Sign-in does not download feature-page chunks');
  assert.equal(count('/api/me'),1,'Anonymous startup detects identity once');
  assert.equal(count('/api/security/status'),0,'Anonymous startup skips MFA status');
  const signInStart=requests.length;
  await fill('input[autocomplete=current-password]',password);await click('登录');
  const afterLogin=await until(async()=>js(`document.body.innerText.includes('开始绑定')?'mfa':([...document.querySelectorAll('button')].some(x=>x.innerText.includes(${str(tenant)}))?'tenant':'')`),'workspace or MFA');
  assert.equal(count('/api/me',signInStart),1,'Login bootstrap calls /api/me once');
  if(afterLogin==='mfa'){
    await fill('input[autocomplete=current-password]',password);await click('开始绑定');
    const secret=await wait('document.querySelector("pre.secret")?.innerText','MFA setup');
    await fill('input[autocomplete=one-time-code]',totp(secret));
    const mfaStart=requests.length;
    await click('确认绑定');
    await click('我已保存');
    await wait("!!document.querySelector('button.tile')",'MFA refresh finishes before checking identity requests');
    assert.equal(count('/api/me',mfaStart),1,'MFA completion explicitly refreshes identity once');
  }
  const reloadStart=requests.length;
  await cdp('Page.reload');
  // Wait for the new document and authenticated tenant picker, not stale DOM.
  await until(()=>requests.length>reloadStart&&count('/api/me',reloadStart)>0,'authenticated reload sends identity request');
  await wait("!!document.querySelector('button.tile')",'authenticated reload repaints tenant picker');
  assert.equal(count('/api/me',reloadStart),1,'Authenticated reload makes exactly one /api/me request');
  await wait("(()=>{const b=[...document.querySelectorAll('button.tile')].find(x=>x.innerText.includes("+str(tenant)+"));if(!b)return false;b.click();return true;})()",'select tenant after authenticated reload');
  await click('用户管理');
  await wait("!!document.querySelector('table[aria-label=用户管理]')",'members table');
  assert.ok(requests.some(p=>p.split('?')[0].endsWith('/members')&&!new URL(p,url).searchParams.has('includeOptions')),'Member lists use the single canonical response');
  assert.equal(requests.filter(p=>p.endsWith('/member-edit-options')).length,0,'No eager option request');
  async function openTableMenu(label){
    await wait(`(()=>{const b=[...document.querySelectorAll('main button[aria-haspopup=menu]')].find(x=>x.textContent.trim()===${str(label)});if(!b)return false;b.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true,button:0,pointerType:'mouse'}));return true;})()`,'open '+label);
  }
  async function dismissMenu(){
    await cdp('Input.dispatchKeyEvent',{type:'keyDown',key:'Escape',code:'Escape',windowsVirtualKeyCode:27});
    await cdp('Input.dispatchKeyEvent',{type:'keyUp',key:'Escape',code:'Escape',windowsVirtualKeyCode:27});
    await wait("!document.querySelector('[role=menu]')",'menu dismissed');
  }
  await openTableMenu('显示列');
  await wait("(()=>{const b=[...document.querySelectorAll('[role=menuitemcheckbox]')].find(x=>x.textContent==='部门');if(!b)return false;b.click();return true;})()",'toggle department');
  await dismissMenu();
  assert.equal(await js("[...document.querySelectorAll('th')].some(th=>th.textContent==='部门')"),false);
  await openTableMenu('名称'); await click('降序',"document.querySelector('[role=menu]')");
  await wait("!!document.querySelector('th[aria-sort=descending]')",'descending name sort');
  await openTableMenu('状态');
  await wait("(()=>{const b=[...document.querySelectorAll('[role=menuitemcheckbox]')].find(x=>x.textContent.startsWith('所有者'));if(!b)return false;b.click();return true;})()",'select owner status');
  await dismissMenu();
  await wait("!!document.querySelector('tbody tr button[aria-haspopup=menu]')",'filtered member row loaded');
  assert.ok(requests.some(p=>p.includes('/members?') && new URL(p,url).searchParams.get('status')==='owner' && new URL(p,url).searchParams.get('sort')==='desc'));
  await click('重置');
  const originalDark=await js("document.documentElement.classList.contains('dark')");
  for(const width of [1280,390]){
    await cdp('Emulation.setDeviceMetricsOverride',{width,height:800,deviceScaleFactor:1,mobile:width===390});
    for(const dark of [false,true]){
      await js("document.documentElement.classList.toggle('dark',"+dark+")");
      assert.ok(await js("document.documentElement.scrollWidth <= innerWidth + 1"),'members table fits viewport '+width);
      assert.ok(await js("document.querySelector('nav[aria-label=列表分页]').getBoundingClientRect().width <= innerWidth"),'pagination fits viewport');
      await wait(`(() => {
        const labels = document.querySelectorAll('nav[aria-label=列表分页] > div:first-child > span');
        return labels.length === 2 && [...labels].every(label =>
          label.getBoundingClientRect().height <= parseFloat(getComputedStyle(label).lineHeight) + 1);
      })()`,'page size and total each fit on one line at '+width);
    }
  }
  await cdp('Emulation.clearDeviceMetricsOverride');
  await js("document.documentElement.classList.toggle('dark',"+originalDark+")");
  if(fixtureMember){
    const memberRow="[...document.querySelectorAll('tbody tr')].find(row=>row.innerText.includes("+str(fixtureMember)+"))";
    await rowAction(memberRow,'查看');await text('只读详情');
    assert.equal(requests.filter(p=>p.endsWith('/member-edit-options')).length,0,'View never fetches edit options');
    await wait("(()=>{const b=document.querySelector('[aria-label=关闭弹窗]');if(!b)return false;b.click();return true;})()",'close read-only member details');
    await rowAction(memberRow,'编辑');await text('所属组织');
    assert.equal(requests.filter(p=>p.endsWith('/member-edit-options')).length,1,'Open editor loads options once');
    await click('取消',dialog);
  }
  const navigationStart=requests.length;
  await click('角色与权限');
  await wait("!!document.querySelector('table[aria-label=角色与权限]')",'roles table');
  const onNavigate=requests.slice(navigationStart);
  assert.equal(onNavigate.filter(p=>p.split('?')[0].endsWith('/roles')).length,1,'Role page loaded once');
  assert.ok(!onNavigate.some(p=>['context','menu-tree','localization'].includes(p.split('?')[0].split('/').at(-1))),
    'Members → Roles must not refetch translation, menu tree or tenant context');
  console.log('PASS: request counts for anonymous/authenticated login and MFA; members → roles; lazy member options.');
  assert.equal((await js('location.pathname')).split('/').at(-1),'roles');
  await js('history.back()');
  await wait("location.pathname.endsWith('/members')&&!!document.querySelector('table[aria-label=用户管理]')",'router back to members');
  await js('history.forward()');
  await wait("location.pathname.endsWith('/roles')&&!!document.querySelector('table[aria-label=角色与权限]')",'router forward to roles');
  await click('系统配置');await wait('!!document.querySelector(\'table[aria-label="系统配置"]\')','settings table');
  assert.equal(await loaded('configuration'),true,'Configuration chunk loaded on visit');
  assert.equal(await loaded('operations'),false,'Operations still not loaded');
  const deepLink=await js('location.pathname');
  assert.equal(deepLink.split('/').at(-1),'config');
  await cdp('Page.reload');
  await wait("location.pathname.endsWith('/config')&&!!document.querySelector('table[aria-label=系统配置]')",'deep link reload restores configuration');
  assert.equal(await js('location.pathname'),deepLink);
  await click('菜单配置');
  const menuTable = "document.querySelector('table[aria-label=租户菜单管理]')";
  const dictMenuRow = "[...(" + menuTable + "?.rows ?? [])].find(r=>r.cells[2]?.textContent==='dictionary')";
  await wait('!!('+dictMenuRow+')', 'dictionary menu row');
  await rowAction(dictMenuRow,'编辑');
  await fill('[role=dialog] input[maxlength="60"]','验收字典入口');
  await fill('[role=dialog] input[placeholder="reports/monthly"]','reports/dictionary');
  await click('保存',dialog);
  await wait("[...document.querySelectorAll('[data-sidebar=menu-button]')].some(b=>b.textContent==='验收字典入口')",'renamed menu in sidebar');
  await wait("(()=>{const b=document.querySelector('[aria-label=搜索页面和命令]');if(!b)return false;b.click();return true;})()",'open command search');
  await fill('input[role=combobox]','验收字典入口');
  await click('验收字典入口',dialog);
  await wait("location.pathname.endsWith('/reports/dictionary')&&!!document.querySelector('table[aria-label=验收字典入口]')",'command opens the bound component at its configured path');
  await cdp('Page.reload');
  await wait("location.pathname.endsWith('/reports/dictionary')&&!!document.querySelector('table[aria-label=验收字典入口]')",'nested menu path loads directly after refresh');
  await click('菜单配置');
  await wait('!!('+dictMenuRow+')', 'dictionary menu row after reload');
  await rowAction(dictMenuRow,'编辑');
  await fill('[role=dialog] input[maxlength="60"]','数据字典');
  await fill('[role=dialog] input[placeholder="reports/monthly"]','dictionary');
  await click('保存',dialog);
  await wait("!document.querySelector('[role=dialog]')",'menu edit saved');
  await click('系统配置', "document.querySelector('[data-sidebar=sidebar]')");
  await wait("location.pathname.endsWith('/config')&&!!document.querySelector('table[aria-label=系统配置]')",'return from menu acceptance');
  if (await js("[...document.querySelectorAll('[data-sidebar=menu-button]')].some(b=>b.textContent==='平台菜单管理')")) {
    await click('平台菜单管理');
    const platformTable = "document.querySelector('table[aria-label=平台菜单管理]')";
    await wait('!!('+platformTable+')', 'platform menu manager');
    await click('新建节点');await fill('[role=dialog] input[maxlength="60"]','验收目录');await click('保存',dialog);
    const folder = "[...(" + platformTable + "?.rows ?? [])].find(r=>r.cells[0]?.textContent==='验收目录')";
    await wait('!!('+folder+')','created platform directory');
    await rowAction(folder,'新增子项');
    await wait("document.querySelector('[role=dialog]')?.textContent.includes('验收目录')",'prefilled parent');
    await click('取消',dialog);
    await rowAction(folder,'删除');await click('确认');
    await wait('!('+folder+')','platform directory removed');
    await js('history.back()');
    await wait("location.pathname.endsWith('/config')&&!!document.querySelector('table[aria-label=系统配置]')",'return from platform menu manager');
  }
  console.log('PASS: menu editor updates the sidebar and command search; renamed page survives reload.');
  await wait(`(()=>{const trigger=[...document.querySelectorAll('[data-slot="select-trigger"]')].find(x=>!x.disabled);if(!trigger)return false;trigger.focus();return true;})()`,'shadcn page size select');
  /**
   * 通过 CDP 派发按键按下事件。
   * @param key - 按下按键的逻辑键名。
   * @param code - 浏览器使用的物理按键代码。
   * @param vk - Chromium 的 Windows 虚拟键码。
   * @returns 浏览器对输入命令的响应 Promise。
   */
  const keyDown=(key,code,vk)=>cdp('Input.dispatchKeyEvent',{type:'keyDown',key,code,windowsVirtualKeyCode:vk});
  /**
   * 通过 CDP 派发按键释放事件。
   * @param key - 释放按键的逻辑键名。
   * @param code - 浏览器使用的物理按键代码。
   * @param vk - Chromium 的 Windows 虚拟键码。
   * @returns 浏览器对输入命令的响应 Promise。
   */
  const keyUp=(key,code,vk)=>cdp('Input.dispatchKeyEvent',{type:'keyUp',key,code,windowsVirtualKeyCode:vk});
  await keyDown('Enter','Enter',13);await keyUp('Enter','Enter',13);
  await wait('!!document.querySelector(\'[data-slot="select-content"] [role="option"]\')','registered Radix Select popup');
  await wait("(()=>{const option=[...document.querySelectorAll('[role=option]')].find(e=>e.textContent.trim()==='10');if(!option)return false;option.focus();return true;})()",'keyboard focus for page size 10');
  await keyDown('Enter','Enter',13);await keyUp('Enter','Enter',13);
  await wait(`document.querySelector('[data-slot="select-trigger"]')?.innerText.trim()==='10'`,'keyboard selection');
  if(await js("!!document.querySelector('nav[aria-label=列表分页] button[aria-label=末页]:not(:disabled)')")){
    await js("document.querySelector('nav[aria-label=列表分页] button[aria-label=末页]').click()");
    await wait("!!document.querySelector('nav[aria-label=列表分页] button[aria-label=末页]:disabled') && !!document.querySelector('nav[aria-label=列表分页] button[aria-label=首页]:not(:disabled)')",'last page boundary');
    await js("document.querySelector('nav[aria-label=列表分页] button[aria-label=首页]').click()");
    await wait("document.querySelector('nav[aria-label=列表分页] [aria-current=page]')?.textContent==='1'",'first page restored');
  }
  await click('新增');await wait(`${dialog}?.getAttribute('aria-labelledby')`,'accessible create modal');
  await fill('[role=dialog] input:nth-of-type(1)','browser-check');
  await wait(`(()=>{const fields=${dialog}?.querySelectorAll('input');if(fields?.length!==2)return false;Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(fields[1],'browser-test-value');fields[1].dispatchEvent(new Event('input',{bubbles:true}));return true;})()`,'settings value');
  await click('保存',dialog);await text('browser-check');
  assert.equal(await js(`${dialog}===null`),true,'Save leaves editor and updates real list');
  const settingsRow=`[...document.querySelectorAll('tbody tr')].find(row=>row.innerText.includes('browser-check'))`;
  await rowAction(settingsRow,'查看');await text('browser-test-value');
  assert.equal(await js(`!!${dialog}?.querySelector('form')`),false,'Viewing record is not editing');
  await cdp('Input.dispatchKeyEvent',{type:'keyDown',key:'Escape',code:'Escape',windowsVirtualKeyCode:27});
  await cdp('Input.dispatchKeyEvent',{type:'keyUp',key:'Escape',code:'Escape',windowsVirtualKeyCode:27});
  await wait(`${dialog}===null`,'Escape closes details');
  await wait('document.activeElement?.getAttribute("aria-label")==="browser-check的操作"','restores focus');
  await fill('input[type=search]','unmatched-browser-check');await click('筛选');await text('未找到匹配的记录。');await click('重置');await text('browser-check');
  await rowAction(settingsRow,'编辑');await text('编辑配置项');
  await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:740,deviceScaleFactor:1,mobile:true});
  assert.equal(await js(`(()=>{const r=${dialog}.getBoundingClientRect();return r.left>=0&&r.right<=innerWidth+1&&r.top>=0&&r.bottom<=innerHeight+1;})()`),true,'Editor fits a mobile viewport');
  await click('取消',dialog);
  await cdp('Emulation.clearDeviceMetricsOverride');
  await wait(`(()=>{const input=document.querySelector('button[aria-label="账号菜单"]');if(!input)return false;input.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true,button:0,pointerType:'mouse'}));return true;})()`,'profile menu');
  await click('个人资料与会话', "document.querySelector('[role=menu]')");await text('显示偏好');
  /**
   * 打开语言选择框并选择目标语言，等待页面反映语言变化。
   * @param label - 界面显示或验收使用的标签文本。
   * @param option - 目标语言选项的可见文本。
   * @param language - 当前语言标识。
   * @returns 交互与断言完成后的 Promise。
   */
  async function language(label,option,language){
    await wait("(()=>{const label=[...document.querySelectorAll('[data-slot=label]')].find(x=>x.innerText.startsWith("+str(label)+"));const trigger=label?.querySelector('[data-slot=select-trigger]');if(!trigger||trigger.disabled)return false;trigger.focus();return true;})()",label);
    await keyDown('Enter','Enter',13);await keyUp('Enter','Enter',13);
    await wait("(()=>{const option=[...document.querySelectorAll('[role=option]')].find(x=>x.textContent.trim()==="+str(option)+");if(!option)return false;option.focus();return true;})()",option);
    await keyDown('Enter','Enter',13);await keyUp('Enter','Enter',13);
    await wait("document.documentElement.lang==="+str(language),'i18n language '+language);
  }
  await language('界面语言','English','en-US');
  await language('Language','简体中文','zh-CN');
  await wait(`(()=>{const input=[...document.querySelectorAll('[data-slot="label"]')].find(x=>x.innerText.trim()==='紧凑表格')?.querySelector('[data-slot="checkbox"]');if(!input||input.disabled)return false;input.focus();input.click();return true;})()`,'shadcn compact table checkbox');
  await wait(`document.querySelector('[data-slot="checkbox"]')?.getAttribute('aria-checked')==='true'`,'compact table preference');
  await click('系统配置');await wait('!!document.querySelector("table.table-compact")','preference applied across pages');
  const preference=await js(`Object.entries(localStorage).filter(([key])=>key.startsWith('console-kit:table-density:'))`);
  assert.equal(preference.length,1);assert.match(preference[0][0],/^console-kit:table-density:[a-f0-9]{64}$/);assert.equal(preference[0][1],'compact');
  assert.equal(await loaded('auth'),true,'Profile lazy entry visited');
  for(const [name,expected,feature] of [
    ['定时任务','下次执行','operations'], ['成员目录','仅显示你的角色数据范围','tenancy'],
    ['文件管理','文件按租户和权限隔离','files'], ['公告管理','公告','realtime'],
    ['发送通知','站内消息投递','integrations'],
  ]){
    await click(name);await text(expected);
    await until(()=>loaded(feature),'Feature chunk: '+feature);
    if(name==='定时任务'){
      await click('新增');
      await wait("(()=>{const trigger=[...document.querySelectorAll('[role=dialog] label')].find(label=>label.textContent.includes('任务类型'))?.querySelector('[data-slot=select-trigger]');if(!trigger)return false;trigger.focus();return true;})()",'job task type control');
      await keyDown('ArrowDown','ArrowDown',40);await keyUp('ArrowDown','ArrowDown',40);
      await wait("['站内通知','租户摘要','就绪检查'].every(label=>[...document.querySelectorAll('[role=option]')].some(option=>option.textContent===label))",'job types supplied by the service');
      const point=await wait("(()=>{const el=[...document.querySelectorAll('[role=option]')].find(x=>x.textContent==='就绪检查');if(!el)return false;const r=el.getBoundingClientRect();const x=r.left+r.width/2,y=r.top+r.height/2;return el.contains(document.elementFromPoint(x,y))&&{x,y};})()",'readiness task option');
      await cdp('Input.dispatchMouseEvent',{type:'mouseMoved',...point});
      await cdp('Input.dispatchMouseEvent',{type:'mousePressed',...point,button:'left',clickCount:1});
      await cdp('Input.dispatchMouseEvent',{type:'mouseReleased',...point,button:'left',clickCount:1});
      await wait("document.querySelector('[role=dialog]')?.textContent.includes('就绪检查') && !document.querySelector('[role=dialog] textarea')",'readiness task form');
      await click('取消',dialog);
    }
  }
  if(secondTenant){
    /**
     * 等待包含指定名称的租户按钮并点击，进入该工作区。
     * @param name - 验收时要切换到的租户显示名。
     * @returns 按钮被点击后的等待结果。
     */
    function chooseTenant(name){return wait("(()=>{const button=[...document.querySelectorAll('button.tile')].find(x=>x.innerText.includes("+str(name)+"));if(!button)return false;button.click();return true;})()",'select tenant '+name);}
    await click('系统配置');await text('browser-check');
    await fill('input[type=search]','first-tenant-filter');await click('筛选');await text('未找到匹配的记录。');
    await wait("(()=>{const b=document.querySelector('button[aria-label=账号菜单]');if(!b)return false;b.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true,button:0,pointerType:'mouse'}));return true;})()",'open account menu');
    await click('选择租户');await chooseTenant(secondTenant);
    await click('系统配置');await wait("!!document.querySelector('table[aria-label=系统配置]')",'second tenant settings');
    assert.equal(await js("document.querySelector('input[type=search]').value"),'','Filters reset at the tenant boundary');
    assert.equal(await js("document.body.innerText.includes('browser-check')"),false,'Tenant rows do not leak to another page instance');
  }
  const home=await js('location.origin');
  const currentTenant=await js("location.pathname.split('/')[2]");
  assert.ok(currentTenant,'Fixture should be in a tenant workspace');
  const invitePath=await js("(async()=>{const {token}=await (await fetch('/api/csrf')).json();const r=await fetch('/api/t/'+encodeURIComponent("+str(currentTenant)+")+'/invite',{method:'POST',headers:{'Content-Type':'application/json','X-CSRF-TOKEN':token},body:JSON.stringify({email:'fresh-route-fixture@example.test'})});if(!r.ok)throw new Error('fixture invite failed');return (await r.json()).path;})()");
  assert.ok(invitePath.startsWith('/auth/invite#token='));
  await cdp('Page.navigate',{url:home+invitePath});
  await text('接受租户邀请');
  await click('取消');
  await wait("location.pathname==='/'&&location.hash===''",'invitation clears token and returns home');
  await cdp('Page.navigate',{url:home+'/#invite=unrecognized'});
  await text('选择租户');
  assert.equal(await js("document.body.innerText.includes('接受租户邀请')"),false);
  assert.deepEqual(uncaught,[],'No unhandled browser exceptions during the flow');
  console.log('PASS: Chromium + ASP.NET login, real CRUD, browser route history/refresh, language switching, new invitation route, shadcn controls.');
}finally{
  if(ws?.readyState===WebSocket.OPEN)ws.send(JSON.stringify({id:0,method:'Browser.close'}));
  if(chromium.exitCode===null)await new Promise(resolve=>{
    const timeout=setTimeout(()=>chromium.kill(),4000);
    chromium.once('close',()=>{clearTimeout(timeout);resolve();});
  });
  ws?.close();
  await rm(cache,{recursive:true,force:true,maxRetries:8,retryDelay:250});
}

/**
 * 最多轮询 120 次，未满足条件时每轮间隔 100 毫秒。
 * @param check - 每次轮询调用的异步检查函数。
 * @param label - 用于定位超时检查的标签。
 * @returns 第一个为真的检查结果。
 * @throws 轮询耗尽时抛出含标签的超时异常。
 */
async function until(check,label){for(let i=0;i<120;i++){const value=await check();if(value)return value;await delay(100);}throw Error('Timed out: '+label);}
/**
 * 从 Base32 密钥计算当前时间窗口的一次性验证码，供浏览器验证 MFA 交互。
 * @param secret - 用于当前验收账号的 Base32 密钥。
 * @returns 当前窗口对应的验证码字符串。
 */
function totp(secret){
  const alphabet='ABCDEFGHIJKLMNOPQRSTUVWXYZ234567',bits=[...secret.trim()].map(c=>alphabet.indexOf(c).toString(2).padStart(5,'0')).join('');
  const key=Buffer.from(Array.from({length:Math.floor(bits.length/8)},(_,i)=>parseInt(bits.slice(i*8,i*8+8),2)));
  const counter=Buffer.alloc(8);counter.writeBigUInt64BE(BigInt(Math.floor(Date.now()/30000)));
  const h=createHmac('sha1',key).update(counter).digest();return String((h.readUInt32BE(h[19]&15)&0x7fffffff)%1000000).padStart(6,'0');
}
