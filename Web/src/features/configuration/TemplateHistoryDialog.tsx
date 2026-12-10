// 读取内容模板版本历史并处理乐观并发回滚确认。
import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Disclosure, ErrorAlert } from '@/components/console-fields';
import {
  AdminDialog,
  Details,
  PageSearch,
  Pager,
  RecordsTable,
  RowActions,
  timestamp,
  usePageSearch,
} from '@/shared/admin';
import { ApiError, asError } from '@/shared/api/client';
import { queryParams } from '@/shared/api/contracts';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { usePageActions } from '@/shared/page-actions';
import {
  fetchTemplateVersions,
  rollbackContentTemplate,
  type TemplateItem,
  type TemplateRevisionItem,
} from './api';

export const TEMPLATE_CHANNELS: Record<string, string> = {
  text: '站内文本',
  mail: '邮件',
  sms: '短信',
};

/**
 * 提取内容模板名称、版本、渠道、主题和正文的只读详情条目。
 */
export function templateDetailItems(row: TemplateItem) {
  return [
    ['名称', row.name],
    ['版本', row.version],
    ['渠道', TEMPLATE_CHANNELS[row.channel] ?? row.channel],
    ['主题', row.subject],
    ['正文', row.body],
  ] as const;
}

/**
 * 展示模板历史版本并允许有权限的用户按预期版本确认回滚。
 */
export function TemplateHistoryDialog({
  base,
  row,
  onClose,
  onChanged,
}: {
  base: string;
  row: TemplateItem;
  onClose: () => void;
  onChanged: () => void;
}) {
  const can = usePageActions();
  const [page, setPage] = useState(1);
  const [selection, setSelection] = useState<{ row: TemplateRevisionItem; current: number } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const search = usePageSearch(page, setPage);
  const queryUrl =
    operationPath('listTemplateVersions', { tenant: tenantFromBase(base), id: row.id }) +
    '?' +
    queryParams(search.params);
  const resource = useGeneratedResource(queryUrl, (signal) =>
    fetchTemplateVersions(base, row.id, search.params, signal),
  );

  async function rollback() {
    if (!selection) return;
    setBusy(true);
    setError('');
    try {
      await rollbackContentTemplate(base, row.id, {
        version: selection.row.version,
        expectedVersion: selection.current,
      });
      setSelection(null);
      setPage(1);
      resource.reload();
      onChanged();
    } catch (ex: unknown) {
      setError(asError(ex).message);
      if (ex instanceof ApiError && ex.status === 409) {
        setSelection(null);
        resource.reload();
      }
    } finally {
      setBusy(false);
    }
  }

  return (
    <AdminDialog
      title={'模板版本 · ' + row.name}
      description="回滚会写入新版本，不会删除历史记录。"
      busy={busy}
      wide
      onClose={onClose}
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label="模板名称或渠道" />}
        resource={resource}
        name="模板版本"
        headers={['版本', '时间', '操作']}
        rows={resource.data?.items ?? []}
        render={(item) => [
          item.version,
          timestamp(item.at),
          <RowActions name={String(item.version)}>
            <DropdownMenuItem
              onSelect={() => {
                if (resource.data) setSelection({ row: item, current: resource.data.currentVersion });
              }}
            >
              查看版本
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      <Pager
        page={page}
        result={resource.data}
        select={(value) => {
          setSelection(null);
          setPage(value);
        }}
        busy={resource.busy || busy}
      />
      {selection && (
        <div className="mt-4">
          <Details items={templateDetailItems(selection.row)} />
          {can('rollback') && resource.data?.canWrite && selection.row.version !== selection.current && (
            <Disclosure className="mt-3" label="回滚到此版本">
              <Button type="button" variant="destructive" disabled={busy} onClick={rollback}>
                确认回滚模板
              </Button>
            </Disclosure>
          )}
        </div>
      )}
    </AdminDialog>
  );
}
