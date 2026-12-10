import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import {
  RowActions,
  ConfirmBar,
  timestamp,
  RecordsTable,
  Pager,
  Panel,
  PageSearch,
  usePageSearch,
} from '@/shared/admin';
import { Badge } from '@/components/ui/badge';
// 展示当前账号的活动会话并发起撤销操作。
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { useState } from 'react';
import { ErrorAlert, StatusAlert } from '@/components/console-fields';
import { fetchSessions, revokeUserSession, type SessionItem } from './api';

/**
 * 为当前账号分页展示会话，撤销前要求确认；撤销本机会话后通知上层重新认证。
 * @param props - 由调用方提供的组件参数。
 * @param props.onSignedOut - 撤销当前会话后清理本地身份的回调。
 * @returns 传给 React 渲染的界面内容。
 */
export function Sessions({ onSignedOut }: { onSignedOut: () => Promise<void> }) {
  const [confirm, setConfirm] = useState<string | null>(null),
    [pending, setPending] = useState(false),
    [info, setInfo] = useState('');
  const [page, setPage] = useState(1),
    search = usePageSearch(page, setPage);
  const [error, setError] = useState('');
  const resource = useGeneratedResource(operationPath('listSessions', undefined, search.params), (signal) =>
    fetchSessions(search.params, signal),
  );
  const { data, reload: refresh } = resource;
  /**
   * 删除选定的会话；目标为当前会话时执行退出回调，其他情况重新加载列表。
   * @param row - 当前选择的资源记录。
   * @returns 异步操作结束时完成的 Promise。
   */
  async function revoke(row: SessionItem) {
    setPending(true);
    setError('');
    setInfo('');
    try {
      await revokeUserSession(row.id);
      setConfirm(null);
      if (row.current) {
        await onSignedOut();
        return;
      }
      setInfo('指定会话已注销，其他会话保持登录。');
      refresh();
    } catch (e) {
      setError(e instanceof Error ? e.message : '注销会话失败。');
    } finally {
      setPending(false);
    }
  }
  return (
    <Panel
      title="登录会话"
      description="只显示你自己的有效会话。浏览器名称是根据客户端信息判断的，不代表设备身份。"
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {info && <StatusAlert>{info}</StatusAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label="浏览器" />}
        emptyText="暂无有效会话记录。"
        resource={resource}
        name="登录会话"
        headers={['浏览器', '登录时间', '最近活动', '到期时间', '操作']}
        rows={data?.items ?? []}
        render={(row) => [
          <span>
            {row.client || '未知浏览器'} {row.current && <Badge variant="outline">当前会话</Badge>}
          </span>,
          timestamp(row.createdAt),
          timestamp(row.lastSeenAt),
          timestamp(row.expiresAt),
          confirm === row.id ? (
            <ConfirmBar
              title={row.current ? '确认退出当前会话' : '确认注销该会话'}
              busy={pending}
              confirm={() => revoke(row)}
              close={() => setConfirm(null)}
            />
          ) : (
            <RowActions name={row.client || '当前会话'}>
              <DropdownMenuItem disabled={pending} onSelect={() => setConfirm(row.id)}>
                {row.current ? '退出当前会话' : '注销此会话'}
              </DropdownMenuItem>
            </RowActions>
          ),
        ]}
      />
      {data && <Pager page={page} select={setPage} result={data} busy={resource.busy} />}
    </Panel>
  );
}
