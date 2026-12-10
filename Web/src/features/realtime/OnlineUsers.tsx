// 分页查看租户在线连接并支持 MFA 验证后强制断开。
import { useState } from 'react';
import {
  ConfirmBar,
  Pager,
  PageSearch,
  Panel,
  RecordsTable,
  RowActions,
  timestamp,
  usePageSearch,
} from '@/shared/admin';
import { ApiError } from '@/shared/api/client';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { usePageActions } from '@/shared/page-actions';
import type { WorkspaceSecurity } from '@/shared/workspace-context';
import { ErrorAlert } from '@/components/console-fields';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { LogOut, RefreshCw } from 'lucide-react';
import { fetchOnlineUsers, verifyAndDisconnectOnlineUser, type OnlineUserItem } from './api';

export function OnlineUsers({
  base,
  changed,
  security,
  refreshSecurity,
}: {
  base: string;
  changed?: () => void;
  security: WorkspaceSecurity;
  refreshSecurity: (reload?: boolean) => Promise<void>;
}) {
  const can = usePageActions();
  const tenant = tenantFromBase(base);
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const resource = useGeneratedResource(
    operationPath('listOnlineUsers', { tenant }, search.params),
    (signal) => fetchOnlineUsers(base, search.params, signal),
    { poll: 5000 },
  );
  const items = resource.data?.items ?? [];
  const [remove, setRemove] = useState<OnlineUserItem | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [needsCode, setNeedsCode] = useState(!security.recent);
  const [code, setCode] = useState('');

  async function disconnect() {
    if (!remove) return;
    setError('');
    setBusy(true);
    try {
      if (needsCode && !code.trim()) {
        setError('请输入当前验证器验证码。');
        return;
      }
      await verifyAndDisconnectOnlineUser(base, remove.id, needsCode ? code.trim() : undefined);
      if (needsCode) {
        await refreshSecurity();
        setNeedsCode(false);
      }
      setRemove(null);
      resource.reload();
      changed?.();
    } catch (err) {
      if (err instanceof ApiError && err.code === 'mfa_recent_required') setNeedsCode(true);
      setError(err instanceof Error ? err.message : '操作失败。');
    } finally {
      setBusy(false);
      setCode('');
    }
  }

  return (
    <Panel
      title="在线会话"
      description="仅显示当前租户的实时连接。可强制指定浏览器会话退出。"
      action={
        <Button type="button" size="sm" variant="outline" onClick={resource.reload}>
          <RefreshCw />
          刷新
        </Button>
      }
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {remove && can('disconnect') && (
        <>
          <ConfirmBar
            title={`让 ${remove.email} 的这个会话退出？`}
            busy={busy}
            confirm={disconnect}
            close={() => {
              setRemove(null);
              setCode('');
            }}
          >
            此操作不会删除账号。
          </ConfirmBar>
          {needsCode && (
            <Label>
              当前验证器验证码
              <Input autoComplete="one-time-code" value={code} onChange={(e) => setCode(e.target.value)} />
            </Label>
          )}
        </>
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label="在线账号" />}
        emptyText="没有在线会话。"
        resource={resource}
        name="在线会话"
        headers={['邮箱', '连接时间', '最近活动', '操作']}
        rows={items}
        render={(row) => [
          <span>
            {row.email}
            {row.current && (
              <Badge variant="secondary" className="ms-2">
                当前会话
              </Badge>
            )}
          </span>,
          timestamp(row.connectedAt),
          timestamp(row.lastSeenAt),
          row.current
            ? '请在个人会话管理中退出'
            : can('disconnect') && (
                <RowActions name={row.email}>
                  <DropdownMenuItem
                    disabled={busy}
                    onSelect={() => {
                      setError('');
                      setCode('');
                      setNeedsCode(!security.recent);
                      setRemove(row);
                    }}
                  >
                    <LogOut />
                    强制退出
                  </DropdownMenuItem>
                </RowActions>
              ),
        ]}
      />
      <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />
    </Panel>
  );
}
