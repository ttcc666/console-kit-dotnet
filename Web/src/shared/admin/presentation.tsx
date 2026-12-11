import type { ReactNode } from 'react';
import { ApiError } from '@/shared/api/client';
import { ErrorAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { DropdownMenu, DropdownMenuContent, DropdownMenuTrigger } from '@/components/ui/dropdown-menu';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { MoreHorizontal, RefreshCw, TriangleAlert } from 'lucide-react';
import { useRef } from 'react';
import { useTranslator } from '@/shared/workspace-context';

type Close = () => void;

/**
 * 将标签和值按顺序呈现为适应屏幕宽度的描述列表。
 * @param props.items - 要依次展示的标签和值。
 * @returns 以 dl 为根的界面节点。
 */
export function Details({ items }: { items: ReadonlyArray<readonly ReactNode[]> }) {
  return (
    <dl className="m-0 grid gap-3 sm:grid-cols-2">
      {items.map(([label, value]) => (
        <div key={String(label)} className="min-w-0 rounded-lg border border-border p-3">
          <dt className="text-xs font-medium text-muted-foreground">{label}</dt>
          <dd className="mt-1 whitespace-pre-wrap [overflow-wrap:anywhere] text-sm">
            {value === null || value === undefined || value === '' ? '—' : value}
          </dd>
        </div>
      ))}
    </dl>
  );
}

/**
 * 把页面标题、说明、可选操作及主体内容组合成一张卡片。
 * @param props.title - 区域的可见标题。
 * @param props.description - 当前面板说明。
 * @param props.children - 面板主体。
 * @param props.action - 放在标题旁的操作节点。
 * @returns 以 Card 为根的界面节点。
 */
export function Panel({
  title,
  description,
  children,
  action,
}: {
  title: ReactNode;
  description?: ReactNode;
  children?: ReactNode;
  action?: ReactNode;
}) {
  return (
    <Card className="mb-5">
      <CardHeader>
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <CardTitle>{title}</CardTitle>
            {description && <CardDescription className="mt-2">{description}</CardDescription>}
          </div>
          {action}
        </div>
      </CardHeader>
      <CardContent>{children}</CardContent>
    </Card>
  );
}

/**
 * 根据资源错误、加载或空数据状态决定显示反馈还是子内容。
 * @param props.resource - 查询结果、错误和刷新回调。
 * @param props.empty - 是否应展示空数据状态。
 * @param props.emptyText - 空数据提示。
 * @param props.children - 加载成功时的内容。
 * @returns 错误提示、加载骨架、空提示或数据内容。
 */
export function FetchState({
  resource,
  empty = false,
  emptyText,
  children,
}: {
  resource: { data?: unknown; error?: Error | null; reload?: Close };
  empty?: boolean;
  emptyText?: ReactNode;
  children?: ReactNode;
}) {
  const t = useTranslator();
  const resolvedEmptyText = emptyText ?? t('shell.empty_records');
  const { data, error, reload } = resource;
  if (error && !data)
    return (
      <Alert variant="destructive">
        <TriangleAlert aria-hidden="true" />
        <AlertDescription>
          <p>{error.message}</p>
          {!(error instanceof ApiError && [401, 403].includes(error.status)) && (
            <Button type="button" size="sm" className="mt-2" variant="outline" onClick={reload}>
              <RefreshCw data-icon="inline-start" aria-hidden="true" />
              {t('shell.retry')}
            </Button>
          )}
        </AlertDescription>
      </Alert>
    );
  if (!data)
    return (
      <div aria-busy="true" role="status" aria-label={t('shell.loading')} className="space-y-3">
        <Skeleton className="h-6 w-3/5" />
        <Skeleton className="h-6 w-4/5" />
        <Skeleton className="h-6 w-2/3" />
      </div>
    );
  return (
    <>
      {error && (
        <ErrorAlert>
          {t('shell.stale_data_error')}
          {error.message}
        </ErrorAlert>
      )}
      {empty ? (
        <p className="py-6 text-center text-sm text-muted-foreground">{resolvedEmptyText}</p>
      ) : (
        children
      )}
    </>
  );
}

export function RowActions({ name, children }: { name: string; children: ReactNode }) {
  const t = useTranslator();
  const trigger = useRef<HTMLButtonElement>(null);
  return (
    <DropdownMenu modal={false}>
      <DropdownMenuTrigger asChild>
        <Button
          ref={trigger}
          type="button"
          variant="ghost"
          size="icon"
          className="size-8"
          aria-label={name + t('shell.row_actions_suffix')}
        >
          <MoreHorizontal />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" onClickCapture={() => trigger.current?.focus()}>
        {children}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
