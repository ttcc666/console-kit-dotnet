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
import { useTenantWorkspace } from '@/shared/workspace-context';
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
  const { t } = useTenantWorkspace();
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
  const [needsCode, setNeedsCode] = useState(security.mfaEnabled && !security.recent);
  const [code, setCode] = useState('');

  async function disconnect() {
    if (!remove) return;
    setError('');
    setBusy(true);
    try {
      if (needsCode && !code.trim()) {
        setError(t('realtime.mfa_code_required'));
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
      setError(err instanceof Error ? err.message : t('realtime.operation_failed'));
    } finally {
      setBusy(false);
      setCode('');
    }
  }

  return (
    <Panel
      title={t('realtime.online_sessions')}
      description={t('realtime.online_sessions_description')}
      action={
        <Button type="button" size="sm" variant="outline" onClick={resource.reload}>
          <RefreshCw data-icon="inline-start" aria-hidden="true" />
          {t('realtime.refresh')}
        </Button>
      }
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {remove && can('disconnect') && (
        <>
          <ConfirmBar
            title={t('realtime.disconnect_title', { email: remove.email })}
            busy={busy}
            confirm={disconnect}
            close={() => {
              setRemove(null);
              setCode('');
            }}
          >
            {t('realtime.disconnect_description')}
          </ConfirmBar>
          {needsCode && (
            <Label>
              {t('realtime.current_mfa_code')}
              <Input autoComplete="one-time-code" value={code} onChange={(e) => setCode(e.target.value)} />
            </Label>
          )}
        </>
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('realtime.search_online_accounts')} />}
        emptyText={t('realtime.no_online_sessions')}
        resource={resource}
        name={t('realtime.online_sessions')}
        headers={[
          t('realtime.email'),
          t('realtime.connected_at'),
          t('realtime.last_activity'),
          t('realtime.actions'),
        ]}
        rows={items}
        render={(row) => [
          <span>
            {row.email}
            {row.current && (
              <Badge variant="secondary" className="ms-2">
                {t('realtime.current_session')}
              </Badge>
            )}
          </span>,
          timestamp(row.connectedAt),
          timestamp(row.lastSeenAt),
          row.current
            ? t('realtime.sign_out_from_profile')
            : can('disconnect') && (
                <RowActions name={row.email}>
                  <DropdownMenuItem
                    disabled={busy}
                    onSelect={() => {
                      setError('');
                      setCode('');
                      setNeedsCode(security.mfaEnabled && !security.recent);
                      setRemove(row);
                    }}
                  >
                    <LogOut aria-hidden="true" />
                    {t('realtime.force_sign_out')}
                  </DropdownMenuItem>
                </RowActions>
              ),
        ]}
      />
      <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />
    </Panel>
  );
}
