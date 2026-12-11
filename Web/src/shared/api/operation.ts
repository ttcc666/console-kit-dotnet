// 按生成的操作标识填充路径参数并构建请求，保持调用与 OpenAPI 对齐。
import { operations } from '@/generated/routes';
import { ApiError } from './client';
import { translateApiError } from '@/shared/i18n';
import { type Method, type QueryValue, queryParams } from './contracts';

export type OperationId = keyof typeof operations;
type Parameters<S extends string> = S extends `${string}{${infer Name}}${infer Rest}`
  ? Name | Parameters<Rest>
  : never;
type PathParameters<K extends OperationId> = Parameters<(typeof operations)[K][1]>;
type PathArgs<K extends OperationId> = [PathParameters<K>] extends [never]
  ? [params?: undefined, query?: Record<string, QueryValue>]
  : [params: Record<PathParameters<K>, string>, query?: Record<string, QueryValue>];

/**
 * 从生成的路由表读取模板，逐个编码路径段并附加可选查询参数。
 * @typeParam K - 操作标识类型，用于推导路径参数。
 * @param id - 生成的 OpenAPI 操作标识。
 * @param pathArgs - 按顺序包含模板参数对象和可选查询参数的参数组。
 * @returns 可用于同源请求的操作路径。
 * @throws 路径参数缺失、为空或为点段时抛出 ApiError。
 */
export function operationPath<K extends OperationId>(id: K, ...[args, query]: PathArgs<K>) {
  const path = operations[id][1].replace(/\{(\w+)\}/g, (_, name: string) => {
    const value = (args as Record<string, string> | undefined)?.[name];
    if (value == null || value === '' || value === '.' || value === '..')
      throw new ApiError(translateApiError('missing_path_params', 0), 0);
    return encodeURIComponent(value);
  });
  const params = query && queryParams(query).toString();
  return params ? `${path}?${params}` : path;
}

const staticRoutes = new Set<string>();
const dynamicRoutes = new Map<string, RegExp[]>();
/**
 * 转义模板静态文字中的正则元字符。
 * @param text - 要匹配或转义的文字。
 * @returns 可安全嵌入路由匹配正则的文本。
 */
const escape = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
for (const [method, path] of Object.values(operations)) {
  if (!path.includes('{')) staticRoutes.add(`${method} ${path}`);
  else {
    const matcher = path
      .split(/(\{\w+\})/)
      .map((part) => (part.startsWith('{') ? '[^/]+' : escape(part)))
      .join('');
    const routes = dynamicRoutes.get(method) ?? [];
    routes.push(new RegExp(`^${matcher}$`));
    dynamicRoutes.set(method, routes);
  }
}

/**
 * 去掉查询串和尾斜杠，按 HTTP 方法检查路径是否匹配已声明的契约操作。
 * @param method - 要使用的 HTTP 方法。
 * @param path - 带可选查询串的待匹配 API 路径。
 * @throws 未登记的路径或方法组合抛出带 operation_not_declared 的 ApiError。
 */
export function assertOperation(method: Method, path: string) {
  const pathname = path.split('?')[0]?.replace(/\/$/, '') ?? '';
  if (
    !staticRoutes.has(`${method} ${pathname}`) &&
    !dynamicRoutes.get(method)?.some((matcher) => matcher.test(pathname))
  )
    throw new ApiError(translateApiError('operation_not_declared', 0), 0, {
      code: 'operation_not_declared',
    });
}

// Existing route layouts still pass a tenant base string to lazy modules.
// Parse only the canonical base, never accept arbitrary generated-client URLs.
/**
 * 从规范租户基础路径提取并解码唯一的租户路径段。
 * @param base - 形如 /api/t/{tenant} 的租户 API 基础路径。
 * @returns 解码后的租户 ID。
 * @throws 不符合租户路径格式时抛出 ApiError，非法百分号编码触发 URIError。
 */
export function tenantFromBase(base: string): string {
  const match = /^\/api\/t\/([^/]+)$/.exec(base);
  if (!match) throw new ApiError(translateApiError('invalid_tenant_path', 0), 0);
  return decodeURIComponent(match[1]);
}
