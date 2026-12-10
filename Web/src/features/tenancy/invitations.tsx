// 管理租户邀请的签发、查询和撤销。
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

const issueLabels: Record<string, string> = {
  pending: '待接受',
  accepted: '已接受',
  revoked: '已撤销',
  expired: '已过期',
};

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
      setInfo('邀请已撤销，原链接不能再使用。');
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
      title="邀请管理"
      description="撤销邀请不会移除已经加入的成员。"
      busy={pending}
      onClose={onClose}
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {info && <StatusAlert>{info}</StatusAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label="受邀邮箱" />}
        emptyText="暂无邀请记录。"
        resource={resource}
        name="邀请"
        headers={['受邀邮箱', '状态', '发出时间', '到期时间', '关闭时间', '操作']}
        rows={data?.items ?? []}
        render={(row) => [
          row.email,
          issueLabels[row.status] || row.status,
          timestamp(row.created),
          timestamp(row.expires),
          timestamp(row.closed),
          row.status === 'pending' &&
            (confirm === row.id ? (
              <ConfirmBar
                title="确认撤销"
                busy={pending}
                close={() => setConfirm(null)}
                confirm={() => revoke(row)}
              />
            ) : (
              <RowActions name={row.email}>
                <DropdownMenuItem disabled={pending} onSelect={() => setConfirm(row.id)}>
                  撤销邀请
                </DropdownMenuItem>
              </RowActions>
            )),
        ]}
      />
      <Pager page={page} result={data} select={setPage} busy={resource.busy} />
    </AdminDialog>
  );
}
