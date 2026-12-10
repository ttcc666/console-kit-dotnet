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

export default function CacheManagementPage() {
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
      setNotice(`已清除缓存键：${removing}`);
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : '清除失败。');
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
      setNotice(`已批量清除 ${res.updated} 条缓存记录。`);
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : '批量清除失败。');
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title="缓存管理"
      description="查看当前进程内已跟踪的缓存键，支持按单个键或前缀清除。"
      action={
        <div className="flex gap-2">
          <Button type="button" variant="outline" onClick={resource.reload}>
            刷新
          </Button>
          <Button type="button" variant="destructive" onClick={() => setClearAll(true)}>
            清空缓存
          </Button>
        </div>
      }
    >
      {error && !removing && !clearAll && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      {removing && (
        <ConfirmDialog
          title={`清除缓存「${removing}」？`}
          description="清除后下次访问该资源时将重新加载。"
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
          title="批量清除受管缓存？"
          description={
            search.params.q ? `将清除前缀匹配「${search.params.q}」的受管缓存键。` : '将清除全部受管缓存键。'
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
        toolbar={<PageSearch search={search} label="缓存键或分类" />}
        resource={resource}
        name="缓存"
        emptyText="当前没有受管缓存项。"
        headers={['缓存键', '分类', '写入时间', '过期时间', '操作']}
        rows={resource.data?.items ?? []}
        render={(row) => [
          <code className="text-xs">{row.key}</code>,
          <Badge variant="outline">{row.category}</Badge>,
          timestamp(row.createdAt),
          row.expiresAt ? timestamp(row.expiresAt) : '永不过期',
          <RowActions name={row.key}>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setRemoving(row.key);
              }}
            >
              清除缓存
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />}
    </Panel>
  );
}
