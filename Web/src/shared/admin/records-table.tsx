import type { ReactNode, Key } from 'react';
import { useState } from 'react';
import { Label } from '@/components/ui/label';
import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { Button } from '@/components/ui/button';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { Input } from '@/components/ui/input';
import { ArrowDown, ArrowUp, ArrowUpDown, ListFilter, SlidersHorizontal, X } from 'lucide-react';
import { useTranslator } from '../workspace-context';
import { Pager, useTablePreferences } from '../table-pagination';
import { FetchState } from './presentation';
import { asArray } from './utils';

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
  const t = useTranslator();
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
          <ListFilter data-icon="inline-start" aria-hidden="true" />
          {label}
          {selected.length > 0 && ' · ' + selected.length}
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="start" className="max-h-72 overflow-y-auto">
        <Input
          aria-label={t('shell.search_prefix') + label}
          placeholder={t('shell.search_prefix') + label}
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
          <DropdownMenuItem onSelect={() => onChange([])}>
            <X aria-hidden="true" />
            {t('shell.clear_prefix')}
            {label}
          </DropdownMenuItem>
        )}
        {!matches.length && (
          <span className="px-2 py-1 text-sm text-muted-foreground">{t('shell.no_options')}</span>
        )}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

/**
 * 按当前密度渲染表头和记录，可使用指定字段对当前行做本地搜索。
 * @typeParam T - 调用方使用的数据类型。
 * @param props.name - 表格的可访问名称。
 * @param props.headers - 按列顺序展示的表头。
 * @param props.rows - 待处理的行记录。
 * @param props.render - 将当前条目转换成单元格节点。
 * @param props.searchable - 提取单行可搜索字段的函数。
 * @param props.emptyText - 空数据提示。
 * @returns 供 React 渲染的表格和分页节点。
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
  emptyText,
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
  const t = useTranslator();
  const { compact, pageSize } = useTablePreferences();
  const [search, setSearch] = useState('');
  const [hidden, setHidden] = useState<string[]>([]);
  const resolvedEmptyText = emptyText ?? t('shell.empty_data');
  const optional = headers.filter((header, index) => index > 0 && header !== t('shell.actions'));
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
                      <ArrowUpDown data-icon="inline-end" aria-hidden="true" />
                    </Button>
                  </DropdownMenuTrigger>
                  <DropdownMenuContent align="start">
                    {(['asc', 'desc'] as const).map((dir) => (
                      <DropdownMenuItem key={dir} onSelect={() => sort.change(dir)}>
                        {dir === 'asc' ? <ArrowUp aria-hidden="true" /> : <ArrowDown aria-hidden="true" />}
                        {dir === 'asc' ? t('shell.sort_ascending') : t('shell.sort_descending')}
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
              {normalized ? t('shell.no_matching_records') : resolvedEmptyText}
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
              {t('shell.search_records')}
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
                <X data-icon="inline-start" aria-hidden="true" />
                {t('shell.clear_search')}
              </Button>
            )}
          </div>
        )}
        {optional.length > 0 && (
          <DropdownMenu modal={false}>
            <DropdownMenuTrigger asChild>
              <Button className="ms-auto" type="button" variant="outline" size="sm">
                <SlidersHorizontal data-icon="inline-start" aria-hidden="true" />
                {t('shell.show_columns')}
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
