// 定义分页、问题响应及路径参数的通用契约。
import { z } from 'zod';

export const problemSchema = z.object({
  status: z.number().optional(),
  code: z.string().optional(),
  error: z.string().optional(),
  detail: z.string().optional(),
  title: z.string().optional(),
  traceId: z.string().nullable().optional(),
  errors: z.record(z.string(), z.array(z.string())).nullable().optional(),
  details: z.unknown().optional(),
  currentVersion: z.number().nullable().optional(),
  args: z.record(z.string(), z.unknown()).optional(),
});
export type ApiProblem = z.infer<typeof problemSchema>;
export type PageParams = { page: number; pageSize: number; q?: string; from?: number; to?: number };
/**
 * 将行校验器包装为含页码、页大小、后续页标志和记录数组的分页校验器。
 * @typeParam T - 单条记录的校验器类型。
 * @param row - 分页数组中每条记录应匹配的 Zod schema。
 * @returns 分页响应的 Zod schema。
 */
export function pageSchema<T extends z.ZodType>(row: T) {
  return z.object({
    items: z.array(row),
    page: z.number().int(),
    pageSize: z.number().int(),
    total: z.number().int().nonnegative(),
    totalPages: z.number().int().nonnegative(),
    hasNext: z.boolean(),
  });
}
export type PageResult<T> = {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
  hasNext: boolean;
};
/**
 * 将租户 ID 作为单个编码路径段拼接到租户 API 前缀。
 * @param tenant - 当前目标租户的标识。
 * @returns 租户接口基础路径。
 */
export const tenantPath = (tenant: string) => '/api/t/' + encodeURIComponent(tenant);
export type Method = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE' | 'HEAD';

export type QueryValue = string | number | boolean | null | undefined;
/**
 * 跳过 null 与 undefined，把其余查询值转为字符串放入参数集。
 * @param values - 要转换为查询字符串的键值对。
 * @returns 可按 URL 标准序列化的 URLSearchParams。
 */
export function queryParams(values: Record<string, QueryValue>): URLSearchParams {
  const result = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) if (value != null) result.set(key, String(value));
  return result;
}
