// 验证前端请求契约、错误处理和工作区状态的隔离。
import { createConsoleI18n, detectLocale } from '../src/shared/i18n';
import { menuNodeLabel, pageActionLabel, pageRouteLabel } from '../src/shared/locale';
import { createWorkspaceStore } from '../src/app/workspace-state';
import assert from 'node:assert/strict';
import test from 'node:test';
import { z } from 'zod';
import { ApiError, api, download, request, setApiLocale, setCsrf } from '../src/shared/api/client';
import { pageSchema, queryParams, tenantPath } from '../src/shared/api/contracts';
import { identitySchema, loginSchema } from '../src/features/auth/api';
import { recordOptionsSchema } from '../src/shared/records/api';

/**
 * 用同时含启用及停用岗位的候选项验证编辑器契约，确保数值状态标志通过解析后仍然保留。
 */
test('member editor keeps active and inactive position flags', () => {
  const positions = [
    { id: '1', name: 'Active', active: 1 },
    { id: '2', name: 'Inactive', active: 0 },
  ];
  assert.deepEqual(recordOptionsSchema.parse({ positions }).positions, positions);
});

/**
 * 创建带 JSON 类型的模拟 HTTP 响应，允许测试覆盖状态码和响应头。
 * @param value - 要序列化为 JSON 的模拟响应正文。
 * @param status - 要记录或模拟的 HTTP 状态码，默认 200。
 * @param headers - 模拟响应附加或覆盖的响应头，默认 {}。
 * @returns 可由 fetch 消费的 Response。
 */
const response = (value: unknown, status = 200, headers: Record<string, string> = {}) =>
  new Response(JSON.stringify(value), {
    status,
    headers: { 'content-type': 'application/json', ...headers },
  });

/**
 * 以模拟 fetch 检查同源约束、请求头以及 JSON 与 FormData 的序列化，并验证外部地址被拒绝。
 * @returns 异步断言全部执行后完成的 Promise。
 */
test('same-origin HTTP, CSRF, JSON and multipart are consistent', async () => {
  const old = globalThis.fetch;
  const call: Request[] = [];
  /**
   * 记录请求地址与配置，以成功响应驱动同源与 CSRF 断言。
   * @param p - fetch 接收到的请求地址或 Request。
   * @param opts - 构造记录用 Request 的请求选项。
   * @returns 包含 ok 标记的模拟 JSON 响应。
   */
  globalThis.fetch = async (p, opts) => {
    call.push(new Request(p, opts));
    return response({ ok: true });
  };
  try {
    const schema = z.object({ ok: z.boolean() });
    setCsrf('local-fixture-token');
    assert.deepEqual(await api.get('/api/me', schema), { ok: true });
    setApiLocale('en-US');
    await api.post('/api/t/example/items', { name: 'one' }, schema);
    const form = new FormData();
    form.append('file', new Blob(['contents']), 'test.txt');
    await api.post('/api/t/example/upload', form, schema);
    /**
     * 取出指定次序的模拟请求头以验证传输行为。
     * @param i - 已捕获请求的零基索引。
     * @returns 所记录请求的 headers。
     */
    const h = (i: number) => call[i].headers;
    assert.equal(call[0].credentials, 'include');
    assert.equal(h(0).has('X-CSRF-TOKEN'), false);
    assert.equal(h(0).get('Accept-Language'), 'zh-CN');
    assert.equal(h(1).get('X-CSRF-TOKEN'), 'local-fixture-token');
    assert.equal(h(1).get('Accept-Language'), 'en-US');
    assert.equal(h(1).get('Content-Type'), 'application/json');
    assert.match(h(2).get('Content-Type') ?? '', /^multipart\/form-data; boundary=/);
    assert.equal((await call[2].formData()).get('file') instanceof Blob, true);
    assert.equal(call[1].redirect, 'error');
    await assert.rejects(api.get('//external.invalid/destination', schema), ApiError);
    assert.equal(call.length, 3, 'non-local requests may not receive cookies or anti-forgery tokens');
  } finally {
    globalThis.fetch = old;
    setApiLocale('zh-CN');
    setCsrf('');
  }
});

test('API errors translate stable codes and interpolate structured arguments', async () => {
  const old = globalThis.fetch;
  let payload: unknown = {
    status: 409,
    code: 'order_number_exists',
    error: '旧版冲突提示',
    args: { orderNo: 'A001' },
  };
  let status = 409;
  globalThis.fetch = async () => response(payload, status);
  try {
    setApiLocale('en-US');
    await assert.rejects(request('/api/orders'), (error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(error.message, 'Order number A001 already exists.');
      return true;
    });
    payload = {
      status: 413,
      code: 'files.transfer_export_rows_limit',
      error: '导出超过 100 行。',
      args: { maxRows: 100 },
    };
    status = 413;
    await assert.rejects(request('/api/t/demo/transfer/export'), (error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(error.message, 'Export exceeds 100 rows.');
      return true;
    });
    payload = {
      status: 400,
      code: 'identity.invalid_new_password',
      error: '新密码无效，长度须为 8–64 位。',
      args: { min: 8, max: 64 },
    };
    status = 400;
    await assert.rejects(request('/api/me/password'), (error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(error.message, 'Invalid new password; length must be 8–64 characters.');
      return true;
    });
    payload = { status: 400, code: 'configuration.invalid_template_fields', error: '旧版提示' };
    await assert.rejects(request('/api/t/demo/templates'), (error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(
        error.message,
        'Invalid template key, display name, channel, or body. You may use {{name}} placeholders in the body.',
      );
      return true;
    });
    setApiLocale('zh-CN');
    payload = { status: 409, code: 'order_number_exists', error: '旧版冲突提示', args: { orderNo: 'A001' } };
    status = 409;
    await assert.rejects(request('/api/orders'), (error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(error.message, '订单号 A001 已存在。');
      return true;
    });
  } finally {
    globalThis.fetch = old;
    setApiLocale('zh-CN');
  }
});

/**
 * 模拟带问题详情和重试头的失败响应，检查 ApiError 能保留业务码、字段错误、追踪 ID 和重试值。
 * @returns 异步断言全部执行后完成的 Promise。
 */
test('HTTP errors preserve code, field errors, trace, and Retry-After', async () => {
  const old = globalThis.fetch;
  /**
   * 构造带 Retry-After 和字段问题的 429 响应。
   * @returns 携带限流信息的测试响应。
   */
  globalThis.fetch = async () =>
    response(
      {
        status: 429,
        code: 'rate_limited',
        error: '稍后重试',
        traceId: 'trace-test',
        errors: { page: ['无效页码'] },
      },
      429,
      { 'Retry-After': '7' },
    );
  try {
    await assert.rejects(request('/api/example'), (error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(error.status, 429);
      assert.equal(error.code, 'rate_limited');
      assert.equal(error.traceId, 'trace-test');
      assert.equal(error.retryAfter, '7');
      assert.deepEqual(error.fields.page, ['无效页码']);
      return true;
    });
  } finally {
    globalThis.fetch = old;
  }
});

/**
 * 分别构造契约不符、空成功响应及已取消下载，验证调用方能分别识别错误、空结果和中止。
 * @returns 异步断言全部执行后完成的 Promise。
 */
test('schema mismatch, empty success and aborted downloads stay distinct', async () => {
  const old = globalThis.fetch;
  try {
    /**
     * 提供缺少必需分页字段的 JSON，供响应契约校验拒绝。
     * @returns 格式不符的成功响应。
     */
    globalThis.fetch = async () => response({ items: [], hasMore: false });
    await assert.rejects(
      api.get('/api/example', pageSchema(z.object({ id: z.string() }))),
      (x) => x instanceof ApiError && x.code === 'invalid_response',
    );
    /**
     * 构造 204 无正文成功响应。
     * @returns 状态码为 204 的空响应。
     */
    globalThis.fetch = async () => new Response(null, { status: 204 });
    assert.equal(await api.send('/api/example', 'DELETE'), null);
    /**
     * 构造 202 无正文成功响应，供显式配置与默认模式对比。
     * @returns 状态码为 202 的空响应。
     */
    globalThis.fetch = async () => new Response(null, { status: 202 });
    assert.equal(await request('/api/example', 'POST', undefined, { emptyStatus: 202 }), null);
    await assert.rejects(request('/api/example', 'POST'), /预期数据/);
    const controller = new AbortController();
    controller.abort();
    /**
     * 模拟 fetch 收到取消信号后拒绝请求。
     * @returns 以 AbortError 拒绝的 Promise。
     */
    globalThis.fetch = async () => {
      throw new DOMException('aborted', 'AbortError');
    };
    await assert.rejects(api.get('/api/example', identitySchema, controller.signal), { name: 'AbortError' });
    /**
     * 用 HTML 页面代替预期文件，以验证下载格式检查。
     * @returns 媒体类型为 text/html 的响应。
     */
    globalThis.fetch = async () =>
      new Response('<html>x</html>', { headers: { 'Content-Type': 'text/html' } });
    await assert.rejects(download('/api/example', 'file'), /未返回文件/);
  } finally {
    globalThis.fetch = old;
  }
});

/**
 * 检查包含斜杠的租户标识经过路径编码，分页数据与登录表单按契约接受或拒绝输入。
 */
test('tenant, pagination and login contracts keep correct wire types', () => {
  assert.equal(tenantPath('a/b'), '/api/t/a%2Fb');
  assert.equal(
    queryParams({ page: 1, pageSize: 20, q: '北京 & 上海', draft: false, omit: null }).toString(),
    'page=1&pageSize=20&q=%E5%8C%97%E4%BA%AC+%26+%E4%B8%8A%E6%B5%B7&draft=false',
  );
  assert.equal(
    identitySchema.safeParse({
      email: 'owner@example.test',
      tenants: [{ id: 'demo', name: 'Demo', owner: 1 }],
    }).success,
    true,
  );
  assert.equal(loginSchema.safeParse({ email: 'bad', password: '' }).success, false);
});

test('language packs delivered by the service work for a newly registered locale', () => {
  assert.equal(detectLocale(['ja-JP', 'en-GB']), 'en-US');
  assert.equal(detectLocale(['ja-JP']), 'zh-CN');
  const french = createConsoleI18n('fr-FR', { 'nav.dashboard': 'Tableau de bord' });
  assert.equal(french.t('nav.dashboard'), 'Tableau de bord');
  assert.equal(french.t('auth.login'), '登录');

  const en = createConsoleI18n('en-US');
  const t = (key: string) => en.t(key, { ns: 'console' });
  assert.equal(
    menuNodeLabel({ label: '财务', labelKey: 'nav.dictionary', labels: { 'en-US': 'Finance' } }, 'en-US', t),
    'Finance',
  );
  assert.equal(
    menuNodeLabel({ label: '数据字典', labelKey: 'nav.dictionary', labels: null }, 'en-US', t),
    'Dictionary',
  );
  assert.equal(pageRouteLabel('overview', t), 'Workspace overview');
  assert.equal(pageActionLabel('audit', 'export', t), 'Export audit log');
  assert.equal(en.t('nonexistent.translation_key'), 'nonexistent.translation_key');
});

test('job editor retains all option sets supplied by the service', () => {
  const options = {
    taskTypes: ['tenant_summary', 'custom'],
    scheduleModes: ['cron'],
    misfirePolicies: ['skip'],
    timeZones: ['Asia/Shanghai'],
  };
  assert.deepEqual(recordOptionsSchema.parse(options), options);
});

/**
 * 分别创建两个租户翻译实例，检查覆盖词条相互隔离，缺失文案和中英文默认翻译可按配置取得。
 */
test('tenant dictionaries stay isolated and language defaults fall back', () => {
  const alpha = createConsoleI18n('en-US', { 'nav.dashboard': 'Alpha desk', 'custom.key': 'alpha' });
  const beta = createConsoleI18n('en-US', { 'nav.dashboard': 'Beta desk' });
  assert.equal(alpha.t('nav.dashboard'), 'Alpha desk');
  assert.equal(beta.t('nav.dashboard'), 'Beta desk');
  assert.equal(beta.t('custom.key', { defaultValue: 'public' }), 'public');
  assert.equal(createConsoleI18n('en-US').t('auth.login'), 'Sign in');
  assert.equal(createConsoleI18n('zh-CN').t('auth.login'), '登录');
});

/**
 * 修改一个工作区的指定修订计数，再创建另一工作区，检查其他范围和新工作区的初始状态。
 */
test('Zustand workspace state changes only the requested scope and resets with a new workspace', () => {
  const alpha = createWorkspaceStore();
  const beta = createWorkspaceStore();
  alpha.getState().refreshNavigation();
  alpha.getState().refreshLive();
  assert.equal(alpha.getState().navigationRevision, 1);
  assert.equal(alpha.getState().liveRevision, 1);
  assert.equal(alpha.getState().localeRevision, 0);
  assert.equal(beta.getState().navigationRevision, 0);
});

/**
 * 通过生成的接口发起请求，验证共享传输保留 CSRF、查询参数、字符串大整数标识及二进制响应。
 * @returns 异步断言全部执行后完成的 Promise。
 */
test('generated operations use Axios and share CSRF, query, Snowflake and binary behavior', async () => {
  const { listDelivery, queueDelivery } = await import(
    '../src/generated/endpoints/integrations/integrations'
  );
  const { uploadFile, downloadFile } = await import('../src/generated/endpoints/files/files');
  const { assertOperation, operationPath } = await import('../src/shared/api/operation');
  const old = globalThis.fetch;
  const sent: Request[] = [];
  /**
   * 记录生成客户端的调用，对下载返回二进制数据，对列表返回含大整数标识的 JSON。
   * @param input - fetch 接收到的请求地址或 Request。
   * @param init - 构造记录用 Request 的请求选项。
   * @returns 与请求路径对应的模拟响应。
   */
  globalThis.fetch = async (input, init) => {
    const req = new Request(input, init);
    sent.push(req);
    return req.url.endsWith('/download')
      ? new Response(new Blob(['contents']), { headers: { 'Content-Type': 'application/octet-stream' } })
      : response({ id: '9007199254740993', items: [], page: 1, pageSize: 20, hasNext: false });
  };
  try {
    setCsrf('openapi-fixture-token');
    await listDelivery('alpha', { page: 1, pageSize: 20, q: '中文 & spaced' });
    assert.equal(new URL(sent[0].url).searchParams.get('q'), '中文 & spaced');
    const draft = { title: 'fixture', body: 'fixture', audience: 'all', target: null };
    const queued = await queueDelivery('alpha', draft);
    assert.equal(queued.id, '9007199254740993');
    assert.equal(sent[1].headers.get('X-CSRF-TOKEN'), 'openapi-fixture-token');
    assert.deepEqual(await sent[1].json(), draft);
    await uploadFile('alpha', { file: new Blob(['data']) });
    assert.equal((await sent[2].formData()).get('file') instanceof Blob, true);
    const fileId = '9007199254740993';
    assert.equal(await (await downloadFile('alpha', fileId)).text(), 'contents');
    assert.equal(
      new URL(sent[3].url).pathname,
      operationPath('downloadFile', { tenant: 'alpha', id: fileId }),
    );
    assertOperation('GET', '/api/t/alpha/roles?page=2');
    assert.throws(
      () => assertOperation('GET', '/api/no-contract'),
      (error) => error.code === 'operation_not_declared',
    );
    assert.equal(sent.length, 4);
  } finally {
    globalThis.fetch = old;
    setCsrf('');
  }
});
