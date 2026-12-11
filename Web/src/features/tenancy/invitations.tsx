// 管理租户邀请的签发、查询和撤销。
import { Ban } from 'lucide-react';
import { useState } from 'react';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import {
  RowActions,
  AdminDialog,
  ConfirmBar,
  timestamp,
  RecordsTable,
  Pager,
  PageSearch,
  usePageSearch,
} from '@/shared/admin';
import { ApiError, asError } from '@/shared/api/client';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { ErrorAlert, StatusAlert } from '@/components/console-fields';
import type { ResponsePagedInviteItemItemsItem } from '@/generated/model';
import { fetchInvitations, revokeTenantInvitation } from './api';
import { useWorkspace } from '@/shared/workspace-context';

const knownStatuses = new Set(['pending', 'accepted', 'revoked', 'expired']);

/**
 * 展示租户邀请列表、到期状态和撤销确认。
 */
export function Invitations({
  base,
  refreshKey,
  onClose,
}: {
  base: string;
  refreshKey: number;
  onClose: () => void;
}) {
  const { t } = useWorkspace();
  const [page, setPage] = useState(1);
  const [confirm, setConfirm] = useState<string | null>(null);
  const [pending, setPending] = useState(false);
  const [info, setInfo] = useState('');
  const [error, setError] = useState('');
  const search = usePageSearch(page, setPage);
  const tenant = tenantFromBase(base);

  const resource = useGeneratedResource(
    operationPath('listInvitations', { tenant }, search.params),
    (signal) => fetchInvitations(base, search.params, signal),
    { revision: refreshKey },
  );
  const { data, reload: refresh } = resource;

  async function revoke(row: ResponsePagedInviteItemItemsItem) {
    setPending(true);
    setError('');
    setInfo('');
    try {
      await revokeTenantInvitation(base, row.id);
      setConfirm(null);
      setInfo(t('tenancy.invitations.revoked_notice'));
      refresh();
    } catch (e: unknown) {
      setError(asError(e).message);
      if (e instanceof ApiError && e.status === 409) {
        setConfirm(null);
        refresh();
      }
    } finally {
      setPending(false);
    }
  }

  return (
    <AdminDialog
      title={t('tenancy.invitations.title')}
      description={t('tenancy.invitations.description')}
      busy={pending}
      onClose={onClose}
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {info && <StatusAlert>{info}</StatusAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('tenancy.invitations.email')} />}
        emptyText={t('tenancy.invitations.empty')}
        resource={resource}
        name={t('tenancy.invitations.title')}
        headers={[
          t('tenancy.invitations.email'),
          t('tenancy.field.status'),
          t('tenancy.invitations.created'),
          t('tenancy.invitations.expires'),
          t('tenancy.invitations.closed'),
          t('tenancy.field.actions'),
        ]}
        rows={data?.items ?? []}
        render={(row) => [
          row.email,
          knownStatuses.has(row.status) ? t(`tenancy.invitations.status.${row.status}`) : row.status,
          timestamp(row.created),
          timestamp(row.expires),
          timestamp(row.closed),
          row.status === 'pending' &&
            (confirm === row.id ? (
              <ConfirmBar
                title={t('tenancy.invitations.confirm_revoke')}
                busy={pending}
                close={() => setConfirm(null)}
                confirm={() => revoke(row)}
              />
            ) : (
              <RowActions name={row.email}>
                <DropdownMenuItem disabled={pending} onSelect={() => setConfirm(row.id)}>
                  <Ban aria-hidden="true" />
                  {t('tenancy.invitations.revoke')}
                </DropdownMenuItem>
              </RowActions>
            )),
        ]}
      />
      <Pager page={page} result={data} select={setPage} busy={resource.busy} />
    </AdminDialog>
  );
}
