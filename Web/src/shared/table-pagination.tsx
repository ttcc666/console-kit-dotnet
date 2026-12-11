import React, { createContext, useContext, useEffect, useState, type FormEvent, type ReactNode } from 'react';
import { ChevronFirst, ChevronLast, ChevronLeft, ChevronRight, RotateCcw, Search } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { FieldCheckbox, FieldSelect, FieldOption } from '@/components/console-fields';
import { useTranslator } from './workspace-context';
import type { PageResult } from './api/contracts';

// Only table density and rows per page are durable. Drafts, searches and selected rows never are.
// Scope keys are opaque digests, not addresses or tenant identifiers in plaintext.
type Preferences = {
  compact: boolean;
  setCompact: (compact: boolean) => void;
  ready: boolean;
  pageSize: number;
  setPageSize: (size: number) => void;
};
type Settings = { scope: string; key?: string; pageKey?: string; compact: boolean; pageSize?: number };
const DensityContext = createContext<Preferences>({
  compact: false,
  /**
   * 提供上下文初始状态的空操作；真实的偏好更新由 Provider 安装。
   */
  setCompact: () => {},
  ready: false,
  pageSize: 20,
  /**
   * 提供上下文初始状态的空操作；真实的偏好更新由 Provider 安装。
   */
  setPageSize: () => {},
});
/**
 * 从本地存储读取列表密度；存储不可用时采用常规密度。
 * @param key - 当前账号与租户的表格密度存储键。
 * @returns 已存储 compact 时为 true。
 */
const readDensity = (key: string) => {
  try {
    return localStorage.getItem(key) === 'compact';
  } catch {
    return false;
  }
};
export const listPageSizes = [10, 20, 50];
/**
 * 从本地存储读取分页大小，并限制在页面支持的选项内。
 * @param key - 当前账号与租户的分页存储键。
 * @returns 有效的每页条数，其他情况使用 20。
 */
const readPageSize = (key: string) => {
  try {
    const n = Number(localStorage.getItem(key));
    return listPageSizes.includes(n) ? n : 20;
  } catch {
    return 20;
  }
};
/**
 * 加载账号及租户范围内的表格偏好，监听其他标签页的存储变化。
 * @param account - 用于隔离个人偏好或字典的账号。
 * @param tenant - 当前目标租户的标识。
 * @returns 当前密度、分页大小、就绪标记及两项设置方法。
 */
export function useAdminPreferences(
  account: string | null | undefined,
  tenant: string | null | undefined,
): Preferences {
  const scope = JSON.stringify([account?.toLowerCase() || '', tenant || '']);
  const [settings, setSettings] = useState<Settings | null>(null);
  useEffect(() => {
    let active = true,
      key: string | undefined,
      pageKey: string | undefined;
    if (!account || !globalThis.crypto?.subtle) {
      setSettings({ scope, compact: false });
      return;
    }
    /**
     * 收到当前范围相关的存储事件或存储清空事件后，重新读取表格偏好。
     * @param e - 当前控件或表单触发的事件。
     */
    function sync(e: StorageEvent) {
      if (active && key && pageKey && [null, key, pageKey].includes(e.key))
        setSettings({ scope, key, pageKey, compact: readDensity(key), pageSize: readPageSize(pageKey) });
    }
    globalThis.crypto.subtle
      .digest('SHA-256', new TextEncoder().encode(scope))
      .then((digest) => {
        if (!active) return;
        const opaque = Array.from(new Uint8Array(digest), (byte) => byte.toString(16).padStart(2, '0')).join(
          '',
        );
        key = 'console-kit:table-density:' + opaque;
        pageKey = 'console-kit:table-page-size:' + opaque;
        setSettings({ scope, key, pageKey, compact: readDensity(key), pageSize: readPageSize(pageKey) });
        window.addEventListener('storage', sync);
      })
      .catch(() => {
        if (active) setSettings({ scope, compact: false });
      });
    return () => {
      active = false;
      window.removeEventListener('storage', sync);
    };
  }, [account, scope]);
  const current = settings?.scope === scope ? settings : null;
  return {
    ready: !!current,
    compact: current?.compact ?? false,
    pageSize: current?.pageSize ?? 20,
    /**
     * 更新当前范围的显示密度，并在存储可用时保存设置。
     * @param compact - 是否使用紧凑行间距。
     */
    setCompact: (compact) => {
      if (!current) return;
      try {
        if (current.key) localStorage.setItem(current.key, compact ? 'compact' : 'comfortable');
      } catch {}
      setSettings({ ...current, compact });
    },
    /**
     * 校验所选每页条数，在当前范围内保存并刷新分页设置。
     * @param size - 用户选择的每页记录条数。
     */
    setPageSize: (size) => {
      if (!current || !listPageSizes.includes(size)) return;
      try {
        if (current.pageKey) localStorage.setItem(current.pageKey, String(size));
      } catch {}
      setSettings({ ...current, pageSize: size });
    },
  };
}
/**
 * 将当前账号和租户的表格设置提供给子组件。
 * @param props - 构造 AdminPreferences 的属性对象。
 * @param props.value - 当前租户与账号范围的列表偏好及更新方法。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 DensityContext.Provider 为根的界面节点。
 */
export function AdminPreferences({ value, children }: { value: Preferences; children?: ReactNode }) {
  return <DensityContext.Provider value={value}>{children}</DensityContext.Provider>;
}
/**
 * 读取当前列表偏好及其变更方法。
 * @returns 表格偏好上下文。
 */
export function useTablePreferences() {
  return useContext(DensityContext);
}
/**
 * 用复选框切换表格紧凑模式，偏好尚未加载时禁用。
 * @returns 以 Label 为根的界面节点。
 */
export function TableDensity() {
  const t = useTranslator();
  const { compact, setCompact, ready } = useContext(DensityContext);
  return (
    <Label className="check">
      <FieldCheckbox checked={compact} disabled={!ready} onChange={(e) => setCompact(e.target.checked)} />
      {t('shell.compact_table')}
    </Label>
  );
}

/** 服务端分页信息同时驱动页码窗口、页长偏好和边界按钮。 */
export function Pager({
  page,
  result,
  select,
  busy = false,
}: {
  page: number;
  result?: Pick<PageResult<unknown>, 'page' | 'pageSize' | 'totalPages' | 'total'> | null;
  select: (page: number) => void;
  busy?: boolean;
}) {
  const t = useTranslator();
  const preferences = useTablePreferences();
  const sizeId = React.useId();
  const pages = result?.totalPages ?? 0;
  const last = Math.max(1, pages);
  useEffect(() => {
    if (!busy && result?.page === page && page > last) select(last);
  }, [busy, result?.page, page, last, select]);
  const numbers = [...new Set([1, page - 1, page, page + 1, pages])]
    .filter((n) => n > 0 && n <= pages)
    .sort((a, b) => a - b);
  const disabled = busy || !result;
  return (
    <nav
      aria-label={t('shell.pagination')}
      className="mt-4 flex flex-wrap items-center justify-between gap-3 text-sm"
    >
      <div className="flex flex-wrap items-center gap-2 whitespace-nowrap">
        <Label htmlFor={sizeId} className="sr-only">
          {t('shell.page_size')}
        </Label>
        <FieldSelect
          id={sizeId}
          className="w-16 shrink-0"
          value={result?.pageSize ?? preferences.pageSize}
          disabled={disabled || !preferences.ready}
          onChange={(e) => {
            preferences.setPageSize(Number(e.target.value));
            select(1);
          }}
        >
          {listPageSizes.map((size) => (
            <FieldOption key={size} value={size}>
              {size}
            </FieldOption>
          ))}
        </FieldSelect>
        <span>{t('shell.per_page')}</span>
        {result && (
          <span className="text-muted-foreground">{t('shell.total_items', { count: result.total })}</span>
        )}
      </div>
      {pages > 0 && (
        <div className="flex flex-wrap items-center gap-1">
          <span className="me-2 whitespace-nowrap text-muted-foreground">
            {t('shell.page_number', { page, pages })}
          </span>
          <Button
            type="button"
            size="icon"
            className="size-8"
            variant="outline"
            aria-label={t('shell.first_page')}
            disabled={disabled || page <= 1}
            onClick={() => select(1)}
          >
            <ChevronFirst />
          </Button>
          <Button
            type="button"
            size="icon"
            className="size-8"
            variant="outline"
            aria-label={t('shell.previous_page')}
            disabled={disabled || page <= 1}
            onClick={() => select(page - 1)}
          >
            <ChevronLeft />
          </Button>
          {numbers.map((n, i) => (
            <React.Fragment key={n}>
              {i > 0 && n > numbers[i - 1] + 1 && (
                <span aria-hidden="true" className="px-1">
                  …
                </span>
              )}
              <Button
                type="button"
                size="icon"
                className="size-8"
                aria-label={t('shell.page_aria', { page: n })}
                aria-current={n === page ? 'page' : undefined}
                variant={n === page ? 'default' : 'outline'}
                disabled={disabled}
                onClick={() => select(n)}
              >
                {n}
              </Button>
            </React.Fragment>
          ))}
          <Button
            type="button"
            size="icon"
            className="size-8"
            variant="outline"
            aria-label={t('shell.next_page')}
            disabled={disabled || page >= pages}
            onClick={() => select(page + 1)}
          >
            <ChevronRight />
          </Button>
          <Button
            type="button"
            size="icon"
            className="size-8"
            variant="outline"
            aria-label={t('shell.last_page')}
            disabled={disabled || page >= pages}
            onClick={() => select(pages)}
          >
            <ChevronLast />
          </Button>
        </div>
      )}
    </nav>
  );
}
// Shared server-side filtering; never search only the currently returned page.
/**
 * 维护已提交的关键词和每页条数，搜索或重置时返回第一页。
 * @param page - 当前页码，从 1 开始。
 * @param setPage - 接收新页码的状态更新器。
 * @returns 搜索状态、分页值及提交和重置方法。
 */
export function usePageSearch(page: number, setPage: (n: number) => void) {
  const [q, setQ] = useState('');
  const { pageSize } = useTablePreferences();
  /**
   * 阻止表单导航，读取关键词，并从第一页应用筛选。
   * @param event - 当前交互传入的事件对象。
   */
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    setQ(String(form.get('q') || '').trim());
    setPage(1);
  }
  /**
   * 清空已提交关键词并返回第一页。
   */
  function reset() {
    setQ('');
    setPage(1);
  }
  return { submit, reset, params: { page, pageSize, ...(q ? { q } : {}) } };
}
/**
 * 展示关键词输入框和筛选按钮，将提交与重置交给搜索状态处理。
 * @param props - 构造 PageSearch 的属性对象。
 * @param props.search - usePageSearch 提供的状态及表单动作。
 * @param props.label - 界面显示或验收使用的标签文本，默认 '关键词'。
 * @returns 以 form 为根的界面节点。
 */
export function PageSearch({
  search,
  label,
  filtered = false,
  clear,
}: {
  search: ReturnType<typeof usePageSearch>;
  label?: string;
  filtered?: boolean;
  clear?: () => void;
}) {
  const t = useTranslator();
  const id = React.useId();
  const resolvedLabel = label ?? t('shell.keyword');
  return (
    <form
      className="flex flex-wrap items-center gap-2"
      onSubmit={search.submit}
      onReset={() => {
        search.reset();
        clear?.();
      }}
    >
      <Label htmlFor={id} className="sr-only">
        {resolvedLabel}
      </Label>
      <Input
        id={id}
        name="q"
        type="search"
        maxLength={120}
        placeholder={resolvedLabel}
        className="h-8 w-52"
      />
      <Button size="sm" variant="outline">
        <Search data-icon="inline-start" aria-hidden="true" />
        {t('shell.filter')}
      </Button>
      {(search.params.q || filtered) && (
        <Button type="reset" size="sm" variant="ghost">
          <RotateCcw data-icon="inline-start" aria-hidden="true" />
          {t('shell.reset')}
        </Button>
      )}
    </form>
  );
}
