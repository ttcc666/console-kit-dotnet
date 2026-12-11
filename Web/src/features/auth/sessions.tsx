import { LogOut } from 'lucide-react';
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
import type { Translator } from '@/shared/workspace-context';
import { fetchSessions, revokeUserSession, type SessionItem } from './api';

/**
 * 为当前账号分页展示会话，撤销前要求确认；撤销本机会话后通知上层重新认证。
 * @param props - 由调用方提供的组件参数。
 * @param props.onSignedOut - 撤销当前会话后清理本地身份的回调。
 * @returns 传给 React 渲染的界面内容。
 */
export function Sessions({ onSignedOut, t }: { onSignedOut: () => Promise<void>; t: Translator }) {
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
      setInfo(t('auth.sessions.revoked_notice'));
      refresh();
    } catch (e) {
      setError(e instanceof Error ? e.message : t('auth.sessions.revoke_failed'));
    } finally {
      setPending(false);
    }
  }
  return (
    <Panel title={t('auth.sessions.title')} description={t('auth.sessions.description')}>
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {info && <StatusAlert>{info}</StatusAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('auth.sessions.browser')} />}
        emptyText={t('auth.sessions.empty')}
        resource={resource}
        name={t('auth.sessions.title')}
        headers={[
          t('auth.sessions.browser'),
          t('auth.sessions.created_at'),
          t('auth.sessions.last_seen'),
          t('auth.sessions.expires_at'),
          t('shell.actions'),
        ]}
        rows={data?.items ?? []}
        render={(row) => [
          <span>
            {row.client || t('auth.sessions.unknown_browser')}{' '}
            {row.current && <Badge variant="outline">{t('auth.sessions.current')}</Badge>}
          </span>,
          timestamp(row.createdAt),
          timestamp(row.lastSeenAt),
          timestamp(row.expiresAt),
          confirm === row.id ? (
            <ConfirmBar
              title={
                row.current ? t('auth.sessions.logout_current_confirm') : t('auth.sessions.revoke_confirm')
              }
              busy={pending}
              confirm={() => revoke(row)}
              close={() => setConfirm(null)}
            />
          ) : (
            <RowActions name={row.client || t('auth.sessions.current')}>
              <DropdownMenuItem disabled={pending} onSelect={() => setConfirm(row.id)}>
                <LogOut aria-hidden="true" />
                {row.current ? t('auth.sessions.logout_current') : t('auth.sessions.revoke')}
              </DropdownMenuItem>
            </RowActions>
          ),
        ]}
      />
      {data && <Pager page={page} select={setPage} result={data} busy={resource.busy} />}
    </Panel>
  );
}
