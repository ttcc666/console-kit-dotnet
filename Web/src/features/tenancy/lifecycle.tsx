// 呈现租户生命周期状态以及允许执行的管理操作。
import { ArrowLeft, Eye, Plus, UserCheck, UserPlus } from 'lucide-react';
import { type FormEvent, useState } from 'react';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { RowActions, Pager, Panel, RecordsTable, PageSearch, usePageSearch } from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { verifySecurityCode, type SecurityStatus } from '@/features/auth';
import { ErrorAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import {
  archiveExistingTenant,
  createDirectTenant,
  exportTenantMetadata,
  fetchEnabledTenantPackages,
  fetchTenantLifecycle,
  fetchTenants,
  impersonateTenantOwner,
  onboardNewTenant,
  reissueTenantOnboarding,
  restoreExistingTenant,
  updateTenantBasic,
  updateTenantPlan,
  type ResponsePagedTenantItem,
  type ResponseTenantLifecycleResult,
  type ResponseTenantLink,
} from './api';

type TenantRow = ResponsePagedTenantItem['items'][number];
import {
  extractPlanValues,
  lifecycleStates,
  TenantActionDialog,
  TenantDetailDialog,
  type LifecycleActionKind,
  type LifecycleActionState,
} from './TenantLifecycleDialogs';
import { useWorkspace } from '@/shared/workspace-context';

/**
 * 管理租户入驻、套餐和生命周期操作，并在开户成功时展示认领链接。
 */
export function TenantLifecyclePanel({
  status,
  refresh,
  onClose,
}: {
  status: SecurityStatus;
  refresh: () => Promise<void> | void;
  onClose: () => void;
}) {
  const { t } = useWorkspace();
  const [page, setPage] = useState(1);
  const [view, setView] = useState<TenantRow | null>(null);
  const [action, setAction] = useState<LifecycleActionState | null>(null);
  const [link, setLink] = useState<ResponseTenantLink | null>(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const search = usePageSearch(page, setPage);

  const list = useGeneratedResource(operationPath('listTenants', undefined, search.params), (signal) =>
    fetchTenants(search.params, signal),
  );
  const packagesRes = useGeneratedResource(
    operationPath('listAllTenantPackages', undefined, { enabledOnly: true }),
    (signal) => fetchEnabledTenantPackages(signal),
  );
  const enabledPackages = packagesRes.data?.items ?? [];
  const slug = view?.id;
  const detail = useGeneratedResource(
    slug ? operationPath('getTenantLifecycle', { tenant: slug }) : null,
    (signal) => fetchTenantLifecycle(slug!, signal),
  );

  function begin(name: LifecycleActionKind, source?: ResponseTenantLifecycleResult) {
    setError('');
    setLink(null);
    setAction({ name, source });
  }

  function close() {
    setAction(null);
    setLink(null);
    setError('');
  }

  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!action) return;
    const form = new FormData(e.currentTarget);
    const kind = action.name;
    const targetTenant = action.source?.tenant ?? action.source?.id ?? '';
    setBusy(true);
    setError('');
    try {
      const code = String(form.get('code') ?? '').trim();
      if (status.mfaEnabled && (!status.recent || code)) {
        await verifySecurityCode(code);
        await refresh();
      }
      if (kind === 'invite' || kind === 'direct') {
        const body = {
          slug: String(form.get('slug') ?? ''),
          name: String(form.get('name') ?? ''),
          ownerEmail: String(form.get('ownerEmail') ?? ''),
          ...extractPlanValues(form),
        };
        if (kind === 'invite') {
          setLink(await onboardNewTenant(body));
          setPage(1);
        } else {
          await createDirectTenant(body);
          close();
        }
      } else if (kind === 'plan') {
        await updateTenantPlan(targetTenant, extractPlanValues(form));
        close();
      } else if (kind === 'basic') {
        await updateTenantBasic(targetTenant, {
          name: String(form.get('name') ?? ''),
          active: form.has('active'),
        });
        close();
      } else if (kind === 'reissue') {
        setLink(await reissueTenantOnboarding(targetTenant));
      } else if (kind === 'export') {
        await exportTenantMetadata(targetTenant);
        close();
      } else if (kind === 'archive') {
        await archiveExistingTenant(targetTenant, String(form.get('confirmation') ?? ''));
        close();
      } else {
        await restoreExistingTenant(targetTenant, String(form.get('confirmation') ?? ''));
        close();
      }
      list.reload();
      detail.reload();
    } catch (ex: unknown) {
      setError(asError(ex).message);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title={t('tenancy.lifecycle.platform_title')}
      description={t('tenancy.lifecycle.platform_description')}
      action={
        <div className="actions">
          <Button type="button" onClick={() => begin('invite')}>
            <UserPlus data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.lifecycle.start_onboarding')}
          </Button>
          <Button type="button" variant="outline" onClick={() => begin('direct')}>
            <Plus data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.lifecycle.create_direct')}
          </Button>
          <Button type="button" variant="outline" onClick={onClose}>
            <ArrowLeft data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.action.back')}
          </Button>
        </div>
      }
    >
      {error && !action && <ErrorAlert>{error}</ErrorAlert>}
      {view && !action && (
        <TenantDetailDialog detail={detail} onClose={() => setView(null)} onBegin={begin} />
      )}
      {action && (
        <TenantActionDialog
          action={action}
          link={link}
          error={error}
          busy={busy}
          recentMfa={!status.mfaEnabled || status.recent}
          packages={enabledPackages}
          onClose={close}
          onSubmit={submit}
        />
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('tenancy.lifecycle.search_tenants')} />}
        resource={list}
        name={t('tenancy.lifecycle.tenants')}
        headers={[
          t('tenancy.field.name'),
          t('tenancy.field.tenant_id'),
          t('tenancy.field.status'),
          t('tenancy.lifecycle.enabled_members'),
          t('tenancy.lifecycle.seats_limit'),
          t('tenancy.field.actions'),
        ]}
        rows={list.data?.items ?? []}
        render={(row) => [
          row.name,
          row.id,
          lifecycleStates[row.state]
            ? t(`tenancy.lifecycle.state.${lifecycleStates[row.state]}`)
            : row.active
              ? t('tenancy.lifecycle.state.active')
              : t('tenancy.status.disabled'),
          String(row.member_count),
          `${row.occupied_seats} / ${row.max_members ?? t('tenancy.value.unlimited')}`,
          <RowActions name={row.name}>
            <DropdownMenuItem onSelect={() => setView(row)}>
              <Eye aria-hidden="true" />
              {t('tenancy.action.view')}
            </DropdownMenuItem>
            {row.state === 'active' && (
              <DropdownMenuItem
                disabled={busy}
                onSelect={async () => {
                  try {
                    await impersonateTenantOwner(row.id);
                    location.reload();
                  } catch (e: unknown) {
                    setError(e instanceof Error ? e.message : t('tenancy.lifecycle.impersonation_failed'));
                  }
                }}
              >
                <UserCheck aria-hidden="true" />
                {t('tenancy.lifecycle.impersonate_owner')}
              </DropdownMenuItem>
            )}
          </RowActions>,
        ]}
      />
      <Pager page={page} result={list.data} select={setPage} busy={list.busy} />
    </Panel>
  );
}
