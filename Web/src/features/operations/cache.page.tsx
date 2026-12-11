import { RefreshCw, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import {
  ConfirmDialog,
  Pager,
  PageSearch,
  Panel,
  RecordsTable,
  RowActions,
  timestamp,
  usePageSearch,
} from '@/shared/admin';
import { ErrorAlert, StatusAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Badge } from '@/components/ui/badge';
import { clearCachePrefix, fetchCacheKeys, removeCacheKey } from './api';
import { useWorkspace } from '@/shared/workspace-context';

export default function CacheManagementPage() {
  const { t } = useWorkspace();
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const [removing, setRemoving] = useState<string | null>(null);
  const [clearAll, setClearAll] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const resource = useGeneratedResource(operationPath('listCacheKeys', undefined, search.params), (signal) =>
    fetchCacheKeys(search.params, signal),
  );

  async function removeOne() {
    if (!removing) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await removeCacheKey(removing);
      setRemoving(null);
      setNotice(t('operations.cache.removed', { key: removing }));
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : t('operations.cache.clear_failed'));
    } finally {
      setBusy(false);
    }
  }

  async function clearBatch() {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const res = await clearCachePrefix(search.params.q || '');
      setClearAll(false);
      setNotice(t('operations.cache.cleared_count', { count: res.updated }));
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : t('operations.cache.clear_batch_failed'));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title={t('operations.cache.title')}
      description={t('operations.cache.description')}
      action={
        <div className="flex gap-2">
          <Button type="button" variant="outline" onClick={resource.reload}>
            <RefreshCw data-icon="inline-start" aria-hidden="true" />
            {t('operations.refresh')}
          </Button>
          <Button type="button" variant="destructive" onClick={() => setClearAll(true)}>
            <Trash2 data-icon="inline-start" aria-hidden="true" />
            {t('operations.cache.clear_all')}
          </Button>
        </div>
      }
    >
      {error && !removing && !clearAll && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      {removing && (
        <ConfirmDialog
          title={t('operations.cache.remove_title', { key: removing })}
          description={t('operations.cache.remove_description')}
          busy={busy}
          error={error}
          onClose={() => {
            setRemoving(null);
            setError('');
          }}
          onConfirm={removeOne}
        />
      )}
      {clearAll && (
        <ConfirmDialog
          title={t('operations.cache.clear_batch_title')}
          description={
            search.params.q
              ? t('operations.cache.clear_prefix_description', {
                  prefix: search.params.q,
                })
              : t('operations.cache.clear_all_description')
          }
          busy={busy}
          error={error}
          onClose={() => {
            setClearAll(false);
            setError('');
          }}
          onConfirm={clearBatch}
        />
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('operations.cache.search')} />}
        resource={resource}
        name={t('operations.cache.records')}
        emptyText={t('operations.cache.empty')}
        headers={[
          t('operations.cache.key'),
          t('operations.category'),
          t('operations.created_at'),
          t('operations.expires_at'),
          t('operations.actions'),
        ]}
        rows={resource.data?.items ?? []}
        render={(row) => [
          <code className="text-xs">{row.key}</code>,
          <Badge variant="outline">{row.category}</Badge>,
          timestamp(row.createdAt),
          row.expiresAt ? timestamp(row.expiresAt) : t('operations.cache.never_expires'),
          <RowActions name={row.key}>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setRemoving(row.key);
              }}
            >
              <Trash2 aria-hidden="true" />
              {t('operations.cache.remove')}
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />}
    </Panel>
  );
}
