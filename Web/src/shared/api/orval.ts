// 将 Orval 生成的 Axios 参数转换为项目共用的请求和下载调用。
import type { AxiosRequestConfig } from 'axios';
import { downloadResponse, request } from './client';
import { queryParams, type Method } from './contracts';

export type ErrorType<_T> = import('./client').ApiError;
export type BodyType<T> = T;
type TransportOptions = { signal?: AbortSignal; emptyStatus?: 202 };

/**
 * 将 Orval 的 URL、查询参数、正文与取消信号转换为控制台请求配置。
 * @typeParam T - 调用方使用的数据类型。
 * @param input - Orval 提供的 Axios 请求配置。
 * @param options - 覆盖生成请求配置的取消选项。
 * @returns 统一客户端解析的生成接口结果。
 */
export async function orvalRequest<T>(input: AxiosRequestConfig, options?: TransportOptions): Promise<T> {
  const params = queryParams(input.params ?? {}).toString();
  const path = String(input.url ?? '');
  const url = params ? path + (path.includes('?') ? '&' : '?') + params : path;
  const signal = options?.signal ?? (input.signal as AbortSignal | undefined);
  if (input.responseType === 'blob') return (await downloadResponse(url, signal)) as T;
  const body: unknown = input.data;
  return request<T>(url, String(input.method ?? 'GET').toUpperCase() as Method, body, {
    signal,
    emptyStatus: options?.emptyStatus,
  });
}
