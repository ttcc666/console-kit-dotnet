// 统一处理同源请求、CSRF、下载和错误响应，保留服务端返回的诊断信息。
import axios, { type AxiosResponse } from 'axios';
import type { z } from 'zod';
import { problemSchema, type ApiProblem, type Method } from './contracts';
import { detectLocale, setErrorLocale, translateApiError } from '@/shared/i18n';

export class ApiError extends Error {
  readonly code?: string;
  readonly traceId?: string | null;
  readonly fields: Record<string, string[]>;
  /**
   * 从 API 问题响应提取业务码、追踪标识及字段错误，保留状态码与重试响应头。
   * @param message - 提供给用户或日志的错误说明。
   * @param status - 要记录或模拟的 HTTP 状态码。
   * @param data - 可选的结构化 API 问题详情。
   * @param retryAfter - 服务端 Retry-After 响应头的原始值。
   */
  constructor(
    message: string,
    readonly status: number,
    readonly data?: ApiProblem,
    readonly retryAfter?: string | null,
  ) {
    super(message);
    this.name = 'ApiError';
    this.code = data?.code;
    this.traceId = data?.traceId;
    this.fields = data?.errors ?? {};
  }
}
/**
 * 将未知异常转换为可展示的错误。
 * @param value - 捕获到的任意异常值。
 * @returns 原 Error 或含默认中文消息的新 Error。
 */
export function asError(value: unknown): Error {
  return value instanceof Error ? value : new Error(translateApiError('unknown_error', 0));
}

let csrf = '';
let apiLocale: string = detectLocale();
export function setApiLocale(locale: string) {
  apiLocale = locale;
  setErrorLocale(locale);
}
/**
 * 更新当前会话的 CSRF 令牌，供后续写请求构造请求头。
 * @param token - 此会话供写请求附带的 CSRF 令牌。
 */
export function setCsrf(token: string) {
  csrf = token;
}
export type RequestOptions = { signal?: AbortSignal; schema?: z.ZodType; emptyStatus?: 202 };
/**
 * 按同源路径发起 API 调用，可用 Zod 校验成功响应。
 * @typeParam T - 调用方使用的数据类型。
 * @param path - 以斜杠开头的同源资源路径。
 * @param method - 要使用的 HTTP 方法，默认 'GET'。
 * @param body - 可选请求正文，支持 JSON 数据或 FormData。
 * @param opts - 请求取消、响应校验和空响应配置，默认 {}。
 * @returns 解析成功正文的 Promise；204 或约定的空响应解析为 null。
 * @throws 传输、状态或响应格式错误以 ApiError 拒绝，取消时以 AbortError 拒绝。
 */
export async function request<T = unknown>(
  path: string,
  method: Method = 'GET',
  body?: unknown,
  opts: RequestOptions = {},
): Promise<T> {
  const result = await exchange(path, method, body, opts, false);
  return result as T; // Use a Zod schema where the endpoint has a stable wire contract.
}
// A single Axios transport. Do not use Axios's implicit cookie XSRF header:
// Console Kit negotiates a header token with its ASP.NET Core session.
const transport = axios.create({
  adapter: 'fetch',
  /**
   * 允许所有 HTTP 状态进入统一响应解析流程。
   * @returns 始终为 true。
   */
  validateStatus: () => true,
  withCredentials: true,
  withXSRFToken: false,
});

/**
 * 拒绝协议相对地址、反斜杠、控制字符及跨源目标，解析可信站内路径。
 * @param path - API 的站内相对路径。
 * @returns 含协议和主机的同源绝对 URL。
 * @throws 无效目标抛出状态为 0 的 ApiError。
 */
function localTarget(path: string) {
  const origin = globalThis.location?.origin ?? 'http://localhost';
  if (
    !path.startsWith('/') ||
    path.startsWith('//') ||
    path.includes('\\') ||
    Array.from(path).some((character) => character.charCodeAt(0) < 32)
  )
    throw new ApiError(translateApiError('invalid_api_path', 0), 0);
  const url = new URL(path, origin);
  if (url.origin !== origin) throw new ApiError(translateApiError('invalid_api_path', 0), 0);
  return url.href;
}
/**
 * 按名称读取 Axios 响应头，仅接受单个字符串值。
 * @param res - 要读取响应头的 Axios 响应。
 * @param key - Axios 响应中的小写头名称。
 * @returns 头部文本，非字符串或缺失时为 null。
 */
function header(res: AxiosResponse<unknown>, key: string): string | null {
  const value = res.headers[key];
  return typeof value === 'string' ? value : null;
}
/**
 * 发送带取消信号的同源请求，写请求附加 CSRF 头；特定 401、428 响应会派发会话事件。
 * @param path - API 的站内相对路径。
 * @param method - 要使用的 HTTP 方法。
 * @param body - 可选请求正文，支持 JSON 数据或 FormData。
 * @param options - 本次调用的配置。
 * @param options.signal - 用于取消在途查询或下载的 AbortSignal。
 * @param options.schema - 负责解析与校验数据的 Zod schema。
 * @param options.emptyStatus - 额外允许无正文的成功状态码。
 * @param raw - 是否直接返回成功的原始 Axios 响应。
 * @returns 成功时按模式返回 Axios 响应、解析后的数据或空响应值。
 * @throws 网络、HTTP 或响应契约错误以 ApiError 拒绝；取消以 AbortError 拒绝。
 */
async function exchange(
  path: string,
  method: Method,
  body: unknown,
  { signal, schema, emptyStatus }: RequestOptions,
  raw: boolean,
): Promise<unknown> {
  const url = localTarget(path);
  const multipart = body instanceof FormData;
  let res: AxiosResponse<unknown>;
  try {
    res = await transport.request<unknown>({
      url,
      method,
      signal,
      env: { fetch: globalThis.fetch },
      fetchOptions: { redirect: 'error' },
      responseType: raw ? 'blob' : 'text',
      data: body === undefined || multipart ? body : JSON.stringify(body),
      headers: {
        'Accept-Language': apiLocale,
        'Content-Type': body !== undefined && !multipart ? 'application/json' : false,
        ...(method !== 'GET' && method !== 'HEAD' ? { 'X-CSRF-TOKEN': csrf } : {}),
      },
    });
  } catch (error) {
    if (signal?.aborted || axios.isCancel(error) || asError(error).name === 'AbortError')
      throw new DOMException(translateApiError('request_aborted', 0), 'AbortError');
    throw new ApiError(translateApiError('network', 0), 0);
  }
  const ok = res.status >= 200 && res.status < 300;
  if (raw && ok) return res;
  let json: unknown = null;
  if (header(res, 'content-type')?.includes('json')) {
    try {
      json = JSON.parse(res.data instanceof Blob ? await res.data.text() : String(res.data));
    } catch {
      /* invalid JSON */
    }
  }
  if (!ok) {
    const parsed = problemSchema.safeParse(json);
    const problem = parsed.success ? parsed.data : undefined;
    if (
      res.status === 401 &&
      !['/api/login', '/api/me', '/api/csrf'].includes(path) &&
      !path.startsWith('/api/invite/')
    )
      globalThis.window?.dispatchEvent(new Event('ck:session-ended'));
    if (
      res.status === 428 &&
      ['mfa_enrollment_required', 'mfa_verification_required'].includes(problem?.code ?? '') &&
      !path.startsWith('/api/security')
    )
      globalThis.window?.dispatchEvent(new Event('ck:security-check'));
    throw new ApiError(
      translateApiError(problem?.code, res.status, problem?.args),
      res.status,
      problem,
      header(res, 'retry-after'),
    );
  }
  // 仅明确约定空响应的操作跳过正文解析；其余成功响应仍要验证数据。
  if (res.status === 204 || (res.status === emptyStatus && !res.data)) return null;
  if (json == null)
    throw new ApiError(translateApiError('unexpected_empty_response', res.status), res.status);
  if (!schema) return json;
  const decoded = schema.safeParse(json);
  if (!decoded.success)
    throw new ApiError(translateApiError('invalid_response', res.status), res.status, {
      code: 'invalid_response',
    });
  return decoded.data;
}

export const api = {
  /**
   * 按 GET 读取站内资源，并以给定 schema 解析成功正文。
   * @typeParam T - 调用方使用的数据类型。
   * @param path - API 的站内相对路径。
   * @param schema - 负责解析与校验数据的 Zod schema。
   * @param signal - 用于取消在途查询或下载的 AbortSignal。
   * @returns 通过校验的数据 Promise。
   */
  get<T>(path: string, schema: z.ZodType<T>, signal?: AbortSignal) {
    return request<T>(path, 'GET', undefined, { schema, signal });
  },
  /**
   * 使用 POST 提交正文，并以给定 schema 解析写入结果。
   * @typeParam T - 调用方使用的数据类型。
   * @param path - API 的站内相对路径。
   * @param body - 可选请求正文，支持 JSON 数据或 FormData。
   * @param schema - 负责解析与校验数据的 Zod schema。
   * @returns 通过校验的数据 Promise。
   */
  post<T>(path: string, body: unknown, schema: z.ZodType<T>) {
    return request<T>(path, 'POST', body, { schema });
  },
  /**
   * 使用 PUT 提交更新，并以给定 schema 解析更新结果。
   * @typeParam T - 调用方使用的数据类型。
   * @param path - API 的站内相对路径。
   * @param body - 可选请求正文，支持 JSON 数据或 FormData。
   * @param schema - 负责解析与校验数据的 Zod schema。
   * @returns 通过校验的数据 Promise。
   */
  put<T>(path: string, body: unknown, schema: z.ZodType<T>) {
    return request<T>(path, 'PUT', body, { schema });
  },
  /**
   * 使用指定写入方法提交可选正文，沿用会话的 CSRF 令牌。
   * @param path - API 的站内相对路径。
   * @param method - 要使用的 HTTP 方法。
   * @param body - 可选请求正文，支持 JSON 数据或 FormData。
   * @returns 统一请求客户端解析的响应 Promise。
   */
  send(path: string, method: Exclude<Method, 'GET' | 'HEAD'>, body?: unknown) {
    return request(path, method, body);
  },
};

/**
 * 取得文件后创建临时下载链接，清理文件名、触发点击，并在一分钟后释放对象 URL。
 * @param path - API 的站内相对路径。
 * @param name - 建议保存的文件名，非法文件名字符替换为下划线，默认 'download'。
 * @returns 浏览器已触发下载后的 Promise。
 */
export async function download(path: string, name = 'download') {
  const res = await readBinary(path);
  saveBlob(res.data, name);
}

/**
 * 将已下载的 Blob 触发浏览器保存，清理文件名并在一分钟后释放对象 URL。
 * @param blob - 服务端返回的二进制数据。
 * @param name - 建议保存的文件名，非法字符替换为下划线，默认 'download'。
 */
export function saveBlob(blob: Blob, name = 'download') {
  const link = document.createElement('a'),
    url = URL.createObjectURL(blob);
  link.href = url;
  link.download = String(name || 'download').replace(/[\x00-\x1f<>:"/\\|?*]/g, '_');
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 60000);
}

/**
 * 请求原始 Blob，并拦截缺少附件头的 HTML 响应。
 * @param path - API 的站内相对路径。
 * @param signal - 用于取消在途查询或下载的 AbortSignal。
 * @returns 携带 Blob 正文和响应头的 Axios 响应。
 * @throws 请求失败或返回无附件声明的 HTML 时拒绝。
 */
async function readBinary(path: string, signal?: AbortSignal) {
  const res = (await exchange(path, 'GET', undefined, { signal }, true)) as AxiosResponse<Blob>;
  if (!header(res, 'content-disposition') && (header(res, 'content-type') || '').includes('text/html'))
    throw new ApiError(translateApiError('download_empty', res.status), res.status);
  return res;
}
/**
 * 读取站内二进制资源，保留调用方传入的取消信号。
 * @param path - API 的站内相对路径。
 * @param signal - 用于取消在途查询或下载的 AbortSignal。
 * @returns 响应正文 Blob 的 Promise。
 */
export async function downloadResponse(path: string, signal?: AbortSignal): Promise<Blob> {
  return (await readBinary(path, signal)).data;
}
