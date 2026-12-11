// 读取内容模板版本历史并处理乐观并发回滚确认。
import { Eye, RotateCcw } from 'lucide-react';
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
import { type Translator, useWorkspace } from '@/shared/workspace-context';
import {
  fetchTemplateVersions,
  rollbackContentTemplate,
  type TemplateItem,
  type TemplateRevisionItem,
} from './api';

export const templateChannels = (t: Translator): Record<string, string> => ({
  text: t('configuration.templates.channelText'),
  mail: t('configuration.templates.channelMail'),
  sms: t('configuration.templates.channelSms'),
});

/**
 * 提取内容模板名称、版本、渠道、主题和正文的只读详情条目。
 */
export function templateDetailItems(row: TemplateItem, t: Translator) {
  const channels = templateChannels(t);
  return [
    [t('configuration.common.name'), row.name],
    [t('configuration.common.version'), row.version],
    [t('configuration.templates.channel'), channels[row.channel] ?? row.channel],
    [t('configuration.templates.subject'), row.subject],
    [t('configuration.templates.body'), row.body],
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
  const { t } = useWorkspace();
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
      title={`${t('configuration.templates.versionTitle')} · ${row.name}`}
      description={t('configuration.templates.rollbackDescription')}
      busy={busy}
      wide
      onClose={onClose}
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('configuration.templates.nameOrChannel')} />}
        resource={resource}
        name={t('configuration.templates.versionTitle')}
        headers={[
          t('configuration.common.version'),
          t('configuration.common.time'),
          t('configuration.common.actions'),
        ]}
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
              <Eye aria-hidden="true" />
              {t('configuration.common.viewVersion')}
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
          <Details items={templateDetailItems(selection.row, t)} />
          {can('rollback') && resource.data?.canWrite && selection.row.version !== selection.current && (
            <Disclosure className="mt-3" label={t('configuration.templates.rollbackToVersion')}>
              <Button type="button" variant="destructive" disabled={busy} onClick={rollback}>
                <RotateCcw data-icon="inline-start" aria-hidden="true" />
                {t('configuration.templates.confirmRollback')}
              </Button>
            </Disclosure>
          )}
        </div>
      )}
    </AdminDialog>
  );
}
