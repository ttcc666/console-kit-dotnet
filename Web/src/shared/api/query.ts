// 配置查询缓存并封装资源加载、刷新和会话切换后的缓存清理。
import { useEffect, useRef } from 'react';
import { QueryClient, useQuery } from '@tanstack/react-query';
import { ApiError } from './client';

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: false,
      staleTime: 0,
      gcTime: 5 * 60 * 1000,
      refetchOnWindowFocus: false,
    },
  },
});

/**
 * 按查询键前缀使匹配的接口缓存失效，触发在用查询重新加载。
 * @param queryKey - 查询键或前缀数组。
 */
export function invalidateApiPrefix(queryKey: readonly unknown[]) {
  void queryClient.invalidateQueries({ queryKey });
}

/**
 * 取消正在进行的查询，并清空当前 QueryClient 的缓存。
 */
export function resetApiQueries() {
  void queryClient.cancelQueries();
  queryClient.clear();
}

export type Resource<T> = { data: T | null; error: Error | null; busy: boolean; reload: () => void };

/**
 * 按路径复用查询缓存，支持取消、前台轮询及版本变化刷新；认证错误时清空显示数据。
 * @typeParam T - 调用方使用的数据类型。
 * @param path - API 的站内相对路径。
 * @param load - 接收取消信号的资源加载器。
 * @param options - 本次调用的配置。
 * @param options.poll - 刷新间隔毫秒数，0 表示禁用轮询，默认 0。
 * @param options.revision - 外部数据修订号，变化时触发同路径重新读取，默认 0。
 * @returns 当前数据、错误、加载标记和刷新方法。
 */
export function useGeneratedResource<T>(
  path: string | null | false | undefined,
  load: (signal: AbortSignal) => Promise<T>,
  {
    poll = 0,
    revision = 0,
    staleTime = 0,
    queryKey,
  }: { poll?: number; revision?: number; staleTime?: number; queryKey?: readonly unknown[] } = {},
): Resource<T> {
  const previous = useRef({ path, revision });
  const query = useQuery({
    queryKey: queryKey ?? ['api', path || null],
    /**
     * 将查询缓存提供的取消信号传给资源加载器。
     * @param context - 查询框架提供的加载上下文。
     * @param context.signal - 用于取消在途查询或下载的 AbortSignal。
     * @returns 加载器返回的数据 Promise。
     */
    queryFn: ({ signal }) => load(signal),
    enabled: !!path,
    staleTime,
    refetchInterval: poll > 0 ? poll : false,
    refetchIntervalInBackground: false,
  });
  const refetch = query.refetch;
  useEffect(() => {
    const old = previous.current;
    previous.current = { path, revision };
    if (path && old.path === path && old.revision !== revision) void refetch();
  }, [path, revision, refetch]);
  const error = query.error;
  const authError = error instanceof ApiError && [401, 403, 428].includes(error.status);
  return {
    data: !path || authError ? null : (query.data ?? null),
    error: !path ? null : error,
    busy: !!path && query.isFetching,
    /**
     * 当前有有效路径时触发异步重新读取。
     */
    reload: () => {
      if (path) void refetch();
    },
  };
}
