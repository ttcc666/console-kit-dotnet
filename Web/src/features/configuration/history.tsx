// 分页展示配置版本，并处理选择历史版本后的回滚操作。
import { Eye, X } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/button';
import { ErrorAlert, StatusAlert } from '@/components/console-fields';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import {
  AdminDialog,
  ConfirmBar,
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
import { useWorkspace } from '@/shared/workspace-context';
import type { RecordRow } from '@/shared/records/api';
import { type ConfigHistoryItem, fetchConfigHistory, rollbackConfigVersion } from './api';

const historyActionKeys: Record<string, string> = {
  baseline: 'configuration.history.baseline',
  create: 'configuration.history.create',
  created: 'configuration.history.create',
  update: 'configuration.history.update',
  updated: 'configuration.history.update',
  rollback: 'configuration.history.rollback',
};

/**
 * 分页加载配置变更，允许有编辑权限的用户按预期版本确认回滚。
 */
export function ConfigHistory({
  base,
  row,
  editable,
  refreshKey,
  onClose,
  onSaved,
}: {
  base: string;
  row: RecordRow;
  editable: boolean;
  refreshKey: number;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useWorkspace();
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<{ item: ConfigHistoryItem; expected: number } | null>(null);
  const [pending, setPending] = useState(false);
  const [info, setInfo] = useState('');
  const [head, setHead] = useState<ConfigHistoryItem | null>(null);
  const search = usePageSearch(page, setPage);
  const [error, setError] = useState('');
  const queryUrl =
    operationPath('listConfigHistory', { tenant: tenantFromBase(base), id: row.id }) +
    '?' +
    queryParams(search.params);
  const resource = useGeneratedResource(
    queryUrl,
    (signal) => fetchConfigHistory(base, row.id, search.params, signal),
    { revision: refreshKey },
  );
  const { data, reload: refresh } = resource;

  // 只从第一页缓存最新版本，翻看旧页时仍可对照当前配置。
  useEffect(() => {
    if (data?.items && page === 1) setHead(data.items[0] ?? null);
  }, [data, page]);

  function flip(next: number) {
    setSelected(null);
    setInfo('');
    setPage(next);
  }

  async function rollback() {
    if (!selected) return;
    setPending(true);
    setError('');
    setInfo('');
    try {
      const next = await rollbackConfigVersion(base, row.id, selected.item.version, {
        expectedVersion: selected.expected,
      });
      setSelected(null);
      setPage(1);
      refresh();
      onSaved();
      setInfo(
        `${t('configuration.history.rollbackSuccess')} ${next.version}. ${t('configuration.history.originalRetained')}`,
      );
    } catch (cause: unknown) {
      if (cause instanceof ApiError && cause.status === 412) {
        setSelected(null);
        refresh();
        setError(t('configuration.history.updatedConflict'));
      } else {
        setError(asError(cause).message);
      }
    } finally {
      setPending(false);
    }
  }

  return (
    <AdminDialog
      title={`${t('configuration.history.title')} · ${row.name || row.id}`}
      busy={pending}
      wide
      onClose={onClose}
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {info && <StatusAlert>{info}</StatusAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('configuration.history.search')} />}
        emptyText={t('configuration.history.empty')}
        resource={resource}
        name={t('configuration.history.title')}
        headers={[
          t('configuration.common.version'),
          t('configuration.history.actionType'),
          t('configuration.common.time'),
          t('configuration.history.actor'),
          t('configuration.history.sourceVersion'),
          t('configuration.common.actions'),
        ]}
        rows={data?.items ?? []}
        render={(item) => [
          item.version,
          item.version === data?.currentVersion
            ? t('configuration.history.current')
            : historyActionKeys[item.action]
              ? t(historyActionKeys[item.action])
              : item.action,
          timestamp(item.at),
          item.actor || t('configuration.history.system'),
          item.sourceVersion ?? '—',
          <RowActions name={String(item.version)}>
            <DropdownMenuItem
              onSelect={() => {
                // 保存预览时的版本号，供用户确认回滚时检测并发变更。
                setInfo('');
                if (data) setSelected({ item, expected: data.currentVersion });
              }}
            >
              <Eye aria-hidden="true" />
              {t('configuration.common.viewVersion')}
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      {data && selected && (
        <div className="panel revision-panel">
          <h3>
            {t('configuration.common.version')} {selected.item.version}
          </h3>
          <div className="diff">
            <div>
              <b>
                {head?.version === selected.expected
                  ? `${t('configuration.history.currentVersion')} ${head.version}`
                  : t('configuration.history.currentValueRefresh')}
              </b>
              <pre>{head?.version === selected.expected ? head.key + ' = ' + head.value : '—'}</pre>
            </div>
            <div>
              <b>{t('configuration.history.selectedVersion')}</b>
              <pre>{selected.item.key + ' = ' + selected.item.value}</pre>
            </div>
          </div>
          {editable && selected.item.version !== selected.expected && (
            <p className="muted">{t('configuration.templates.rollbackDescription')}</p>
          )}
          {editable && selected.item.version !== selected.expected ? (
            <ConfirmBar
              title={t('configuration.templates.confirmRollback')}
              busy={pending}
              confirm={rollback}
              close={() => setSelected(null)}
            />
          ) : (
            <Button type="button" variant="outline" onClick={() => setSelected(null)}>
              <X data-icon="inline-start" aria-hidden="true" />
              {t('configuration.common.close')}
            </Button>
          )}
        </div>
      )}
      <Pager page={page} select={flip} result={data} busy={resource.busy} />
    </AdminDialog>
  );
}
