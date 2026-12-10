// 提供管理页面共用的格式化、分页和偏好设置工具。
import type { ReactNode, Key } from 'react';
import { ApiError } from '@/shared/api/client';
import { useRef, useState } from 'react';
import { Label } from '@/components/ui/label';
import { ErrorAlert } from '@/components/console-fields';
import { Pager, useTablePreferences } from './table-pagination';
export {
  AdminPreferences,
  TableDensity,
  Pager,
  PageSearch,
  useAdminPreferences,
  usePageSearch,
  useTablePreferences,
} from './table-pagination';
import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import {
  ArrowUpDown,
  ListFilter,
  MoreHorizontal,
  SlidersHorizontal,
  RefreshCw,
  TriangleAlert,
  X,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert';
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '@/components/ui/alert-dialog';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { Skeleton } from '@/components/ui/skeleton';
import { Input } from '@/components/ui/input';

export const esc = encodeURIComponent;
/**
 * 检查接口字段是否为数组，供动态列表进行遍历。
 * @typeParam T - 数组元素的预期类型。
 * @param value - 待检查的接口字段。
 * @returns 原数组，其他输入返回空数组。
 */
export function asArray<T = unknown>(value: unknown): T[] {
  return Array.isArray(value) ? value : [];
}
/**
 * 格式化管理页面时间戳，识别秒、毫秒和可解析的日期字符串。
 * @param value - Unix 秒、毫秒值或可解析的时间字符串。
 * @returns 本地时间文本，无可显示时间时返回占位符。
 */
export function timestamp(value: number | string | null | undefined) {
  if (value === null || value === undefined || value === '') return '—';
  const n =
    typeof value === 'number'
      ? value
      : typeof value === 'string' && /^\d+$/.test(value)
        ? Number(value)
        : NaN;
  const time = Number.isFinite(n) ? new Date(n < 100000000000 ? n * 1000 : n) : new Date(value);
  return Number.isNaN(time.valueOf()) ? '—' : time.toLocaleString();
}

type Close = () => void;
/**
 * 展示可调整宽度的管理对话框，按忙碌状态控制关闭并恢复原焦点。
 * @param props - 构造 AdminDialog 的属性对象。
 * @param props.title - 区域的可见标题。
 * @param props.description - 关联当前面板或操作的说明文本。
 * @param props.onClose - 请求关闭对话框时调用。
 * @param props.busy - 异步操作是否进行中，用于禁用重复操作，默认 false。
 * @param props.wide - 是否使用更宽的对话框布局，默认 false。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 Dialog 为根的界面节点。
 */
export function AdminDialog({
  title,
  description,
  onClose,
  busy = false,
  wide = false,
  children,
}: {
  title: ReactNode;
  description?: ReactNode;
  onClose: Close;
  busy?: boolean;
  wide?: boolean;
  children?: ReactNode;
}) {
  const originalFocus = useRef<HTMLElement | null>(null);
  if (
    originalFocus.current === null &&
    typeof document !== 'undefined' &&
    document.activeElement instanceof HTMLElement
  )
    originalFocus.current = document.activeElement;
  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open && !busy) onClose();
      }}
    >
      <DialogContent
        showCloseButton={false}
        className={
          'console-content admin-dialog z-[61] block overflow-y-auto overscroll-contain p-4 sm:p-6 ' +
          (wide ? 'sm:max-w-4xl' : 'sm:max-w-xl')
        }
        onInteractOutside={(e) => e.preventDefault()}
        onEscapeKeyDown={(e) => {
          if (busy) e.preventDefault();
        }}
        onCloseAutoFocus={(e) => {
          if (originalFocus.current?.isConnected) {
            e.preventDefault();
            originalFocus.current.focus({ preventScroll: true });
          }
        }}
      >
        <DialogHeader className="mb-4 flex-row items-start justify-between gap-3 text-start">
          <div className="min-w-0">
            <DialogTitle className="!mt-0 max-w-full break-words">{title}</DialogTitle>
            <DialogDescription>{description || '完成操作后可关闭此弹窗，返回列表。'}</DialogDescription>
          </div>
          <DialogClose asChild>
            <Button
              type="button"
              variant="ghost"
              size="icon"
              className="-me-1 shrink-0"
              aria-label="关闭弹窗"
              disabled={busy}
            >
              <X />
            </Button>
          </DialogClose>
        </DialogHeader>
        {children}
      </DialogContent>
    </Dialog>
  );
}
/**
 * 将标签和值按顺序呈现为适应屏幕宽度的描述列表。
 * @param props - 构造 Details 的属性对象。
 * @param props.items - 要依次展示或整理的条目。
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
 * @param props - 构造 Panel 的属性对象。
 * @param props.title - 区域的可见标题。
 * @param props.description - 关联当前面板或操作的说明文本。
 * @param props.children - 放入该组件内容区域的 React 节点。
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
 * @param props - 构造 FetchState 的属性对象。
 * @param props.resource - 含查询结果、错误、忙碌状态与刷新函数的资源。
 * @param props.empty - 是否应展示空数据状态，默认 false。
 * @param props.emptyText - 空数据状态下显示的提示语，默认 '暂无记录。'。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 对应状态的错误提示、加载骨架、空提示或数据内容。
 */
export function FetchState({
  resource,
  empty = false,
  emptyText = '暂无记录。',
  children,
}: {
  resource: { data?: unknown; error?: Error | null; reload?: Close };
  empty?: boolean;
  emptyText?: ReactNode;
  children?: ReactNode;
}) {
  const { data, error, reload } = resource;
  if (error && !data)
    return (
      <Alert variant="destructive">
        <TriangleAlert aria-hidden="true" />
        <AlertDescription>
          <p>{error.message}</p>
          {!(error instanceof ApiError && [401, 403].includes(error.status)) && (
            <Button type="button" size="sm" className="mt-2" variant="outline" onClick={reload}>
              <RefreshCw />
              重试
            </Button>
          )}
        </AlertDescription>
      </Alert>
    );
  if (!data)
    return (
      <div aria-busy="true" role="status" aria-label="正在加载" className="space-y-3">
        <Skeleton className="h-6 w-3/5" />
        <Skeleton className="h-6 w-4/5" />
        <Skeleton className="h-6 w-2/3" />
      </div>
    );
  return (
    <>
      {error && <ErrorAlert>刷新失败，以下是上次获取的数据。{error.message}</ErrorAlert>}
      {empty ? <p className="py-6 text-center text-sm text-muted-foreground">{emptyText}</p> : children}
    </>
  );
}
export function RowActions({ name, children }: { name: string; children: ReactNode }) {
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
          aria-label={name + '的操作'}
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

export function FacetFilter({
  label,
  options,
  selected,
  onChange,
}: {
  label: string;
  options: { id: string; label: string; count: number }[];
  selected: string[];
  onChange: (values: string[]) => void;
}) {
  const [query, setQuery] = useState('');
  const matches = options.filter((option) =>
    option.label.toLocaleLowerCase().includes(query.trim().toLocaleLowerCase()),
  );
  return (
    <DropdownMenu
      modal={false}
      onOpenChange={(open) => {
        if (!open) setQuery('');
      }}
    >
      <DropdownMenuTrigger asChild>
        <Button type="button" variant="outline" size="sm" className="border-dashed">
          <ListFilter />
          {label}
          {selected.length > 0 && ' · ' + selected.length}
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="start" className="max-h-72 overflow-y-auto">
        <Input
          aria-label={'搜索' + label}
          placeholder={'搜索' + label}
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          onKeyDown={(e) => {
            if (e.key.length === 1) e.stopPropagation();
          }}
          className="mb-1 h-8"
        />
        {matches.map((option) => (
          <DropdownMenuCheckboxItem
            key={option.id}
            checked={selected.includes(option.id)}
            onSelect={(event) => event.preventDefault()}
            onCheckedChange={(checked) =>
              onChange(checked ? [...selected, option.id] : selected.filter((id) => id !== option.id))
            }
          >
            {option.label}
            <span className="ms-auto ps-4 tabular-nums text-muted-foreground">{option.count}</span>
          </DropdownMenuCheckboxItem>
        ))}
        {selected.length > 0 && (
          <DropdownMenuItem onSelect={() => onChange([])}>清除{label}</DropdownMenuItem>
        )}
        {!matches.length && <span className="px-2 py-1 text-sm text-muted-foreground">暂无选项</span>}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

/**
 * 按当前密度渲染表头和记录，可使用指定字段对当前行做本地搜索。
 * @typeParam T - 调用方使用的数据类型。
 * @param props - 构造 RecordsTable 的属性对象。
 * @param props.name - 提交到表单或标识目标的名称。
 * @param props.headers - 按列顺序展示的表头。
 * @param props.rows - 待处理的行记录。
 * @param props.render - 将当前条目转换成 React 节点的函数。
 * @param props.searchable - 提取单行可搜索字段的函数。
 * @param props.emptyText - 空数据状态下显示的提示语，默认 '暂无数据。'。
 * @returns 供 React 渲染的界面节点。
 */
export function RecordsTable<T>({
  name,
  headers,
  rows,
  render,
  searchable,
  toolbar,
  resource,
  sort,
  emptyText = '暂无数据。',
}: {
  name: string;
  headers: string[];
  rows: T[];
  render: (row: T) => ReactNode[];
  searchable?: (row: T) => unknown[];
  toolbar?: ReactNode;
  resource?: Parameters<typeof FetchState>[0]['resource'];
  sort?: { column: string; direction: 'asc' | 'desc'; change: (direction: 'asc' | 'desc') => void };
  emptyText?: ReactNode;
}) {
  const { compact, pageSize } = useTablePreferences(),
    [search, setSearch] = useState('');
  const [hidden, setHidden] = useState<string[]>([]);
  const optional = headers.filter((header, index) => index > 0 && header !== '操作');
  const columns = headers
    .map((label, index) => ({ label, index }))
    .filter(({ label }) => !hidden.includes(label));
  const normalized = search.trim().toLocaleLowerCase();
  const visible =
    searchable && normalized
      ? rows.filter((row) =>
          asArray(searchable(row)).some(
            (value) => typeof value === 'string' && value.toLocaleLowerCase().includes(normalized),
          ),
        )
      : rows;
  const [localPage, setLocalPage] = useState(1);
  const pageRows = searchable ? visible.slice((localPage - 1) * pageSize, localPage * pageSize) : visible;
  const table = (
    <Table aria-label={name} className={compact ? 'table-compact' : undefined}>
      <TableHeader>
        <TableRow>
          {columns.map(({ label: h }) => (
            <TableHead
              key={h}
              scope="col"
              aria-sort={
                sort?.column === h ? (sort.direction === 'asc' ? 'ascending' : 'descending') : undefined
              }
            >
              {sort?.column === h ? (
                <DropdownMenu>
                  <DropdownMenuTrigger asChild>
                    <Button type="button" variant="ghost" size="sm">
                      {h}
                      <ArrowUpDown />
                    </Button>
                  </DropdownMenuTrigger>
                  <DropdownMenuContent align="start">
                    {(['asc', 'desc'] as const).map((dir) => (
                      <DropdownMenuItem key={dir} onSelect={() => sort.change(dir)}>
                        {dir === 'asc' ? '升序' : '降序'}
                      </DropdownMenuItem>
                    ))}
                  </DropdownMenuContent>
                </DropdownMenu>
              ) : (
                h
              )}
            </TableHead>
          ))}
        </TableRow>
      </TableHeader>
      <TableBody>
        {pageRows.map((row, index) => (
          <TableRow
            key={
              (row as { id?: Key; seq?: Key }).id ??
              (row as { seq?: Key }).seq ??
              (row as { version?: Key }).version ??
              index
            }
          >
            {render(row).map(
              (value, i) =>
                !hidden.includes(headers[i]) && (
                  <TableCell className="max-w-md [overflow-wrap:anywhere] whitespace-normal" key={headers[i]}>
                    {value ?? '—'}
                  </TableCell>
                ),
            )}
          </TableRow>
        ))}
        {!visible.length && (
          <TableRow>
            <TableCell colSpan={columns.length} className="py-7 text-center text-muted-foreground">
              {normalized ? '未找到匹配的记录。' : emptyText}
            </TableCell>
          </TableRow>
        )}
      </TableBody>
    </Table>
  );
  return (
    <>
      <div className="mb-3 flex flex-wrap items-center gap-2">
        {toolbar}
        {searchable && (
          <div className="mb-3 flex flex-wrap items-end gap-x-3">
            <Label>
              搜索记录
              <Input
                type="search"
                value={search}
                maxLength={160}
                onChange={(e) => {
                  setSearch(e.target.value);
                  setLocalPage(1);
                }}
              />
            </Label>
            {search && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="mb-3"
                onClick={() => {
                  setSearch('');
                  setLocalPage(1);
                }}
              >
                清除搜索
              </Button>
            )}
          </div>
        )}
        {optional.length > 0 && (
          <DropdownMenu modal={false}>
            <DropdownMenuTrigger asChild>
              <Button className="ms-auto" type="button" variant="outline" size="sm">
                <SlidersHorizontal />
                显示列
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end">
              {optional.map((header) => (
                <DropdownMenuCheckboxItem
                  key={header}
                  checked={!hidden.includes(header)}
                  onSelect={(e) => e.preventDefault()}
                  onCheckedChange={(checked) =>
                    setHidden(checked ? hidden.filter((h) => h !== header) : [...hidden, header])
                  }
                >
                  {header}
                </DropdownMenuCheckboxItem>
              ))}
            </DropdownMenuContent>
          </DropdownMenu>
        )}
      </div>
      {resource ? <FetchState resource={resource}>{table}</FetchState> : table}
      {searchable && (
        <Pager
          page={localPage}
          select={setLocalPage}
          result={{
            page: localPage,
            pageSize,
            total: visible.length,
            totalPages: Math.ceil(visible.length / pageSize),
          }}
        />
      )}
    </>
  );
}
/**
 * 在页面内显示待确认操作的提示和执行、取消按钮。
 * @param props - 构造 ConfirmBar 的属性对象。
 * @param props.title - 区域的可见标题。
 * @param props.confirm - 确认执行当前操作的回调。
 * @param props.close - 取消当前确认的回调。
 * @param props.busy - 异步操作是否进行中，用于禁用重复操作。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 Alert 为根的界面节点。
 */
export function ConfirmBar({
  title,
  confirm,
  close,
  busy,
  children,
}: {
  title: ReactNode;
  confirm: Close;
  close: Close;
  busy?: boolean;
  children?: ReactNode;
}) {
  return (
    <Alert variant="destructive" className="my-3">
      <TriangleAlert aria-hidden="true" />
      <AlertTitle>{title}</AlertTitle>
      <AlertDescription>
        {children && <p className="text-sm">{children}</p>}
        <div className="mt-2 flex flex-wrap gap-2">
          <Button type="button" variant="destructive" size="sm" disabled={busy} onClick={confirm}>
            确认
          </Button>
          <Button type="button" variant="outline" size="sm" disabled={busy} onClick={close}>
            取消
          </Button>
        </div>
      </AlertDescription>
    </Alert>
  );
}
/**
 * 展示需要明确确认的操作，支持显示错误并在处理期间限制关闭。
 * @param props - 构造 ConfirmDialog 的属性对象。
 * @param props.title - 区域的可见标题。
 * @param props.description - 关联当前面板或操作的说明文本。
 * @param props.error - 当前操作要展示的错误消息。
 * @param props.onClose - 请求关闭对话框时调用。
 * @param props.onConfirm - 确认按钮触发的操作。
 * @param props.busy - 异步操作是否进行中，用于禁用重复操作。
 * @returns 以 AlertDialog 为根的界面节点。
 */
export function ConfirmDialog({
  title,
  description,
  error,
  onClose,
  onConfirm,
  busy,
}: {
  title: ReactNode;
  description?: ReactNode;
  error?: ReactNode;
  onClose: Close;
  onConfirm: Close;
  busy?: boolean;
}) {
  const origin = useRef(document.activeElement instanceof HTMLElement ? document.activeElement : null);
  return (
    <AlertDialog
      open
      onOpenChange={(open) => {
        if (!open && !busy) onClose();
      }}
    >
      <AlertDialogContent
        className="console-content admin-dialog z-[61] overflow-y-auto"
        onEscapeKeyDown={(e) => {
          if (busy) e.preventDefault();
        }}
        onCloseAutoFocus={(e) => {
          if (origin.current?.isConnected) {
            e.preventDefault();
            origin.current.focus({ preventScroll: true });
          }
        }}
      >
        <AlertDialogHeader>
          <AlertDialogTitle>{title}</AlertDialogTitle>
          <AlertDialogDescription>{description}</AlertDialogDescription>
        </AlertDialogHeader>
        {error && <ErrorAlert>{error}</ErrorAlert>}
        <AlertDialogFooter>
          <AlertDialogCancel disabled={busy}>取消</AlertDialogCancel>
          <Button type="button" variant="destructive" disabled={busy} onClick={onConfirm}>
            确认删除
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
