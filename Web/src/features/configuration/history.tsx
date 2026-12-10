// 分页展示配置版本，并处理选择历史版本后的回滚操作。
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
import type { RecordRow } from '@/shared/records/api';
import { type ConfigHistoryItem, fetchConfigHistory, rollbackConfigVersion } from './api';

const historyActions: Record<string, string> = {
  baseline: '升级基线',
  create: '创建',
  created: '创建',
  update: '修改',
  updated: '修改',
  rollback: '回滚',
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
      setInfo('已回滚并保存为新版本 ' + next.version + '，原记录仍保留。');
    } catch (cause: unknown) {
      if (cause instanceof ApiError && cause.status === 412) {
        setSelected(null);
        refresh();
        setError('配置已被更新，请重新选择版本并核对后再回滚。');
      } else {
        setError(asError(cause).message);
      }
    } finally {
      setPending(false);
    }
  }

  return (
    <AdminDialog title={'配置历史 · ' + (row.name || row.id)} busy={pending} wide onClose={onClose}>
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {info && <StatusAlert>{info}</StatusAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label="配置键或操作" />}
        emptyText="暂无其他历史版本。"
        resource={resource}
        name="配置历史"
        headers={['版本', '操作类型', '时间', '操作者', '来源版本', '操作']}
        rows={data?.items ?? []}
        render={(item) => [
          item.version,
          item.version === data?.currentVersion ? '当前' : (historyActions[item.action] ?? item.action),
          timestamp(item.at),
          item.actor || '系统',
          item.sourceVersion ?? '—',
          <RowActions name={String(item.version)}>
            <DropdownMenuItem
              onSelect={() => {
                // 保存预览时的版本号，供用户确认回滚时检测并发变更。
                setInfo('');
                if (data) setSelected({ item, expected: data.currentVersion });
              }}
            >
              查看版本
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      {data && selected && (
        <div className="panel revision-panel">
          <h3>版本 {selected.item.version}</h3>
          <div className="diff">
            <div>
              <b>
                {head?.version === selected.expected
                  ? '当前版本 ' + head.version
                  : '当前值（刷新列表以获取最新）'}
              </b>
              <pre>{head?.version === selected.expected ? head.key + ' = ' + head.value : '—'}</pre>
            </div>
            <div>
              <b>所选版本</b>
              <pre>{selected.item.key + ' = ' + selected.item.value}</pre>
            </div>
          </div>
          {editable && selected.item.version !== selected.expected && (
            <p className="muted">回滚会发布为新版本，不会删除历史。</p>
          )}
          {editable && selected.item.version !== selected.expected ? (
            <ConfirmBar
              title="确认回滚到此版本"
              busy={pending}
              confirm={rollback}
              close={() => setSelected(null)}
            />
          ) : (
            <Button type="button" variant="outline" onClick={() => setSelected(null)}>
              收起
            </Button>
          )}
        </div>
      )}
      <Pager page={page} select={flip} result={data} busy={resource.busy} />
    </AdminDialog>
  );
}
