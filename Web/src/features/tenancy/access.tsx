// 组合成员权限预览和租户所有权管理操作。
import { ArrowLeftRight } from 'lucide-react';
import { type FormEvent, useState } from 'react';
import { Pager, useTablePreferences, AdminDialog, Details, FetchState, RecordsTable } from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { type SecurityStatus, verifySecurityCode } from '@/features/auth';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  FieldCheckbox,
  FieldSelect,
  FieldOption,
  ErrorAlert,
  StatusAlert,
} from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import {
  fetchOrganizationTree,
  fetchOwnership,
  fetchPermissionInspection,
  transferTenantOwnership,
} from './api';
import { useWorkspace } from '@/shared/workspace-context';

type InspectedScope = {
  allowed?: boolean;
  mode?: string;
  includesSelf?: boolean;
  departments?: string[];
};

/**
 * 展示所选成员的有效模块权限和数据范围，使用组织目录解析部门名称。
 */
export function PermissionPreview({
  base,
  member,
  onClose,
}: {
  base: string;
  member: { id: string; name: string };
  onClose: () => void;
}) {
  const { t } = useWorkspace();
  const tenant = tenantFromBase(base);
  const resource = useGeneratedResource(
    operationPath('inspectPermissions', { tenant, memberId: member.id }),
    (signal) => fetchPermissionInspection(base, member.id, signal),
  );
  const org = useGeneratedResource(operationPath('getOrgTree', { tenant }), (signal) =>
    fetchOrganizationTree(base, signal),
  );
  const data = resource.data;
  const scopeLabels: Record<string, string> = {
    all: t('tenancy.scope.all_short'),
    own: t('tenancy.scope.own'),
    department: t('tenancy.scope.department'),
    subtree: t('tenancy.scope.subtree'),
    custom: t('tenancy.scope.custom'),
    union: t('tenancy.scope.union'),
    none: t('tenancy.scope.none'),
  };

  function formatScope(s: InspectedScope | null | undefined) {
    if (!s?.allowed) return t('tenancy.permission.none');
    const labels = new Map((org.data?.flatItems ?? []).map((row) => [row.id, row.name]));
    const groups = s.departments ?? [];
    const names = groups.map((id) => labels.get(id)).filter((v): v is string => Boolean(v));
    return [
      (s.mode && scopeLabels[s.mode]) || s.mode || '—',
      s.includesSelf ? t('tenancy.scope.includes_self') : null,
      groups.length
        ? names.length === groups.length
          ? t('tenancy.scope.departments_prefix') + names.join('、')
          : t('tenancy.scope.departments_count', { count: String(groups.length) })
        : null,
    ]
      .filter(Boolean)
      .join(' · ');
  }

  return (
    <AdminDialog
      title={t('tenancy.access.effective_permissions_title', { name: member.name })}
      wide
      description={t('tenancy.access.preview_description')}
      onClose={onClose}
    >
      <FetchState resource={resource}>
        {data && (
          <>
            <p className="muted">
              {data.tenant} ·{' '}
              {data.user.active
                ? data.user.owner
                  ? t('tenancy.role.owner')
                  : t('tenancy.status.enabled')
                : t('tenancy.status.disabled')}
            </p>
            <RecordsTable
              name={t('tenancy.access.effective_permissions')}
              headers={[
                t('tenancy.field.module'),
                t('tenancy.access.read_source'),
                t('tenancy.access.write_source'),
                t('tenancy.field.menu'),
              ]}
              rows={data.modules}
              searchable={(m) => [m.label, m.key]}
              render={(m) => [
                m.label,
                m.read
                  ? m.readSources.join('、') || t('tenancy.permission.allowed')
                  : t('tenancy.permission.none'),
                m.write
                  ? m.writeSources.join('、') || t('tenancy.permission.allowed')
                  : t('tenancy.permission.none'),
                m.menuVisible ? t('tenancy.access.visible') : t('tenancy.access.hidden'),
              ]}
            />
            {data.dataScopes && (
              <>
                <h3>{t('tenancy.access.data_scopes')}</h3>
                <Details
                  items={[
                    [t('tenancy.access.directory_read'), formatScope(data.dataScopes.directory?.read)],
                    [t('tenancy.access.files_read'), formatScope(data.dataScopes.files?.read)],
                    [t('tenancy.access.files_write'), formatScope(data.dataScopes.files?.write)],
                  ]}
                />
              </>
            )}
          </>
        )}
      </FetchState>
    </AdminDialog>
  );
}

/**
 * 提交租户所有权移交，必要时要求填写当前的二次验证码。
 */
export function OwnershipPanel({
  base,
  status,
  refresh,
  onClose,
}: {
  base: string;
  status: SecurityStatus;
  refresh: (force?: boolean) => Promise<void> | void;
  onClose: () => void;
}) {
  const { t } = useWorkspace();
  const [error, setError] = useState('');
  const [pending, setPending] = useState(false);
  const [done, setDone] = useState(false);
  const [query, setQuery] = useState('');
  const [page, setPage] = useState(1);
  const { pageSize } = useTablePreferences();
  const tenant = tenantFromBase(base);
  const params = { pageSize, page, q: query };

  const resource = useGeneratedResource(operationPath('getTenantOwners', { tenant }, params), (signal) =>
    fetchOwnership(base, params, signal),
  );
  const data = resource.data;

  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setPending(true);
    setError('');
    const values = new FormData(e.currentTarget);
    try {
      if (status.mfaEnabled && !status.recent) {
        await verifySecurityCode(String(values.get('code') ?? ''));
        await refresh();
      }
      await transferTenantOwnership(base, String(values.get('memberId') ?? ''));
      setDone(true);
      await refresh(true);
    } catch (ex: unknown) {
      setError(asError(ex).message);
    } finally {
      setPending(false);
    }
  }

  return (
    <AdminDialog
      title={t('tenancy.access.transfer_owner_title')}
      description={t('tenancy.access.transfer_owner_description')}
      busy={pending}
      onClose={onClose}
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {!done && (
        <Label>
          {t('tenancy.access.search_member_email')}
          <Input
            type="search"
            maxLength={120}
            value={query}
            onChange={(event) => {
              setQuery(event.target.value);
              setPage(1);
            }}
          />
        </Label>
      )}
      {done ? (
        <StatusAlert>{t('tenancy.access.transfer_completed')}</StatusAlert>
      ) : (
        <FetchState resource={resource}>
          {data && (
            <form onSubmit={submit}>
              <p>{t('tenancy.access.transfer_warning')}</p>
              <Pager page={page} result={data} select={setPage} busy={resource.busy} />
              <Label>
                {t('tenancy.access.new_owner')}
                <FieldSelect name="memberId" required>
                  <FieldOption value="">{t('tenancy.action.select')}</FieldOption>
                  {data.items
                    .filter((x) => !status.mfaEnabled || x.enrolled)
                    .map((x) => (
                      <FieldOption value={x.id} key={x.id}>
                        {x.email}
                      </FieldOption>
                    ))}
                </FieldSelect>
              </Label>
              {status.mfaEnabled && !status.recent && (
                <Label>
                  {t('tenancy.access.current_authenticator_code')}
                  <Input name="code" required autoComplete="one-time-code" />
                </Label>
              )}
              <Label className="check">
                <FieldCheckbox required />
                {t('tenancy.access.confirm_transfer')}
              </Label>
              <Button
                disabled={
                  pending ||
                  (status.mfaEnabled ? !data.items.some((x) => x.enrolled) : data.items.length === 0)
                }
              >
                <ArrowLeftRight data-icon="inline-start" aria-hidden="true" />
                {t('tenancy.access.transfer')}
              </Button>
            </form>
          )}
        </FetchState>
      )}
    </AdminDialog>
  );
}
