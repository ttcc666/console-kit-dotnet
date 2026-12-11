// 租户生命周期的查看与执行操作弹窗组件。
import { Archive, Check, FileDown, Link2, Pencil, RotateCcw, SlidersHorizontal } from 'lucide-react';
import { type FormEvent, useEffect, useState } from 'react';
import { AdminDialog, Details, FetchState, timestamp } from '@/shared/admin';
import type { Resource } from '@/shared/api/query';
import { Label } from '@/components/ui/label';
import {
  DateTimePicker,
  ErrorAlert,
  FieldCheckbox,
  FieldOption,
  FieldSelect,
} from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import type {
  ResponseTenantLifecycleResult,
  ResponseTenantLink,
  ResponseTenantPackageOptionListItemsItem,
} from './api';
import { useWorkspace } from '@/shared/workspace-context';

export const lifecycleStates: Record<string, string> = {
  active: 'active',
  suspended: 'suspended',
  invited: 'invited',
  claimed: 'claimed',
  archived: 'archived',
  expired: 'expired',
};

export type LifecycleActionKind =
  | 'invite'
  | 'direct'
  | 'basic'
  | 'plan'
  | 'archive'
  | 'restore'
  | 'reissue'
  | 'export';

export type LifecycleActionState = {
  name: LifecycleActionKind;
  source?: ResponseTenantLifecycleResult;
};

export const lifecycleActionNames: Record<LifecycleActionKind, string> = {
  invite: 'invite',
  direct: 'direct',
  basic: 'basic',
  plan: 'plan',
  archive: 'archive',
  restore: 'restore',
  reissue: 'reissue',
  export: 'export',
};

export function extractPlanValues(form: FormData) {
  const maxRaw = form.get('maxMembers');
  const expRaw = form.get('expiresAt');
  return {
    plan: String(form.get('plan') || 'standard'),
    maxMembers: maxRaw ? Number(maxRaw) : null,
    expiresAt: expRaw ? Math.floor(new Date(String(expRaw)).valueOf() / 1000) : null,
  };
}

function localDate(value: number | null | undefined) {
  if (!value) return '';
  const date = new Date(value * 1000);
  return new Date(date.valueOf() - date.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
}

function PlanFields({
  row,
  packages,
}: {
  row?: ResponseTenantLifecycleResult;
  packages: ResponseTenantPackageOptionListItemsItem[];
}) {
  const { security, t } = useWorkspace();
  const firstPackage = packages[0];
  const [plan, setPlan] = useState(() => String(row?.plan || firstPackage?.code || 'standard'));
  const [maxMembers, setMaxMembers] = useState(() =>
    row?.maxMembers != null
      ? String(row.maxMembers)
      : !row && firstPackage?.maxMembers != null
        ? String(firstPackage.maxMembers)
        : '',
  );
  const [touched, setTouched] = useState(false);

  useEffect(() => {
    if (!touched && !row?.plan && firstPackage && plan === 'standard') {
      setPlan(firstPackage.code);
      setMaxMembers(firstPackage.maxMembers != null ? String(firstPackage.maxMembers) : '');
    }
  }, [firstPackage, touched, row?.plan, plan]);

  const hasCurrent = !row?.plan || packages.some((pkg) => pkg.code === row.plan);
  return (
    <>
      <Label>
        {t('tenancy.lifecycle.plan')}
        <FieldSelect
          name="plan"
          required
          value={plan}
          onValueChange={(next) => {
            setTouched(true);
            setPlan(next);
            const selected = packages.find((pkg) => pkg.code === next);
            if (selected) setMaxMembers(selected.maxMembers != null ? String(selected.maxMembers) : '');
          }}
        >
          {packages.map((pkg) => (
            <FieldOption key={pkg.id} value={pkg.code}>
              {t('tenancy.lifecycle.package_option', {
                name: pkg.name,
                code: pkg.code,
                limit: String(pkg.maxMembers ?? t('tenancy.value.unlimited')),
              })}
            </FieldOption>
          ))}
          {row?.plan && !hasCurrent && (
            <FieldOption key="current" value={row.plan}>
              {t('tenancy.lifecycle.current_plan', { plan: row.plan })}
            </FieldOption>
          )}
          {packages.length === 0 && !row?.plan && (
            <FieldOption key="standard" value="standard">
              {t('tenancy.lifecycle.default_plan')}
            </FieldOption>
          )}
        </FieldSelect>
      </Label>
      <Label>
        {t('tenancy.lifecycle.member_limit')}
        <Input
          name="maxMembers"
          type="number"
          min={1}
          max={100000}
          value={maxMembers}
          onChange={(e) => {
            setTouched(true);
            setMaxMembers(e.target.value);
          }}
        />
      </Label>
      <Label>
        {t('tenancy.lifecycle.expiration_local')}
        <DateTimePicker name="expiresAt" defaultValue={localDate(row?.expiresAt)} />
      </Label>
    </>
  );
}

export function TenantDetailDialog({
  detail,
  onClose,
  onBegin,
}: {
  detail: Resource<ResponseTenantLifecycleResult>;
  onClose: () => void;
  onBegin: (name: LifecycleActionKind, source: ResponseTenantLifecycleResult) => void;
}) {
  const { security, t } = useWorkspace();
  const row = detail.data;
  return (
    <AdminDialog title={t('tenancy.lifecycle.view_tenant')} wide onClose={onClose}>
      <FetchState resource={detail}>
        {row && (
          <>
            <Details
              items={[
                [t('tenancy.field.name'), row.name],
                [t('tenancy.field.tenant_id'), row.tenant],
                [
                  t('tenancy.field.status'),
                  lifecycleStates[row.state]
                    ? t(`tenancy.lifecycle.state.${lifecycleStates[row.state]}`)
                    : row.state,
                ],
                [t('tenancy.lifecycle.plan'), row.plan],
                [
                  t('tenancy.lifecycle.occupied_seats'),
                  `${row.memberCount} / ${row.maxMembers ?? t('tenancy.value.unlimited')}`,
                ],
                [t('tenancy.lifecycle.expiration'), timestamp(row.expiresAt)],
                [t('tenancy.lifecycle.archived_at'), timestamp(row.archivedAt)],
                [t('tenancy.lifecycle.invitation_expires'), timestamp(row.inviteExpiresAt)],
              ]}
            />
            <div className="actions mt-4">
              {row.state !== 'archived' && (
                <Button type="button" variant="outline" onClick={() => onBegin('plan', row)}>
                  <SlidersHorizontal data-icon="inline-start" aria-hidden="true" />
                  {t('tenancy.lifecycle.edit_plan')}
                </Button>
              )}
              {['active', 'suspended'].includes(row.state) && (
                <Button type="button" variant="outline" onClick={() => onBegin('basic', row)}>
                  <Pencil data-icon="inline-start" aria-hidden="true" />
                  {t('tenancy.lifecycle.edit_basic')}
                </Button>
              )}
              {row.state === 'archived' ? (
                <Button type="button" variant="outline" onClick={() => onBegin('restore', row)}>
                  <RotateCcw data-icon="inline-start" aria-hidden="true" />
                  {t('tenancy.lifecycle.restore_tenant')}
                </Button>
              ) : (
                <Button type="button" variant="outline" onClick={() => onBegin('archive', row)}>
                  <Archive data-icon="inline-start" aria-hidden="true" />
                  {t('tenancy.lifecycle.archive_tenant')}
                </Button>
              )}
              {['invited', 'claimed'].includes(row.state) && (
                <Button type="button" variant="outline" onClick={() => onBegin('reissue', row)}>
                  <Link2 data-icon="inline-start" aria-hidden="true" />
                  {t('tenancy.lifecycle.reissue_link')}
                </Button>
              )}
              <Button type="button" variant="outline" onClick={() => onBegin('export', row)}>
                <FileDown data-icon="inline-start" aria-hidden="true" />
                {t('tenancy.lifecycle.export_metadata')}
              </Button>
            </div>
          </>
        )}
      </FetchState>
    </AdminDialog>
  );
}

export function TenantActionDialog({
  action,
  link,
  error,
  busy,
  recentMfa,
  packages,
  onClose,
  onSubmit,
}: {
  action: LifecycleActionState;
  link: ResponseTenantLink | null;
  error: string;
  busy: boolean;
  recentMfa: boolean;
  packages: ResponseTenantPackageOptionListItemsItem[];
  onClose: () => void;
  onSubmit: (e: FormEvent<HTMLFormElement>) => Promise<void>;
}) {
  const { security, t } = useWorkspace();
  return (
    <AdminDialog
      title={t(`tenancy.lifecycle.action.${lifecycleActionNames[action.name]}`)}
      busy={busy}
      onClose={onClose}
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {link ? (
        <>
          <p>{t('tenancy.lifecycle.link_warning')}</p>
          <Label>
            {t('tenancy.lifecycle.onboarding_link')}
            <Input readOnly value={location.origin + link.path} onFocus={(e) => e.target.select()} />
          </Label>
          <p>
            {t('tenancy.lifecycle.expires')}
            {timestamp(link.inviteExpiresAt)}
          </p>
        </>
      ) : (
        <form key={action.name} onSubmit={onSubmit}>
          {['invite', 'direct'].includes(action.name) && (
            <>
              <Label>
                {t('tenancy.field.tenant_id')}
                <Input name="slug" required pattern="[a-z0-9][a-z0-9\-]{0,39}" />
              </Label>
              <Label>
                {t('tenancy.field.tenant_name')}
                <Input name="name" required maxLength={120} />
              </Label>
              <Label>
                {action.name === 'direct' && security.mfaEnabled
                  ? t('tenancy.lifecycle.existing_mfa_owner_email')
                  : t('tenancy.lifecycle.owner_email')}
                <Input name="ownerEmail" type="email" maxLength={254} required />
              </Label>
            </>
          )}
          {['plan', 'invite', 'direct'].includes(action.name) && (
            <PlanFields row={action.source} packages={packages} />
          )}
          {action.name === 'basic' && (
            <>
              <Label>
                {t('tenancy.field.tenant_name')}
                <Input name="name" maxLength={120} required defaultValue={action.source?.name} />
              </Label>
              <Label className="check">
                <FieldCheckbox name="active" defaultChecked={action.source?.state === 'active'} />
                {t('tenancy.lifecycle.enable_tenant')}
              </Label>
            </>
          )}
          {['archive', 'restore'].includes(action.name) && (
            <Label>
              {t('tenancy.lifecycle.confirm_tenant_id', { tenant: action.source?.tenant ?? '' })}
              <Input name="confirmation" required maxLength={40} />
            </Label>
          )}
          {action.name === 'reissue' && <p>{t('tenancy.lifecycle.reissue_warning')}</p>}
          {action.name === 'export' && <p>{t('tenancy.lifecycle.export_warning')}</p>}
          {!recentMfa && (
            <Label>
              {t('tenancy.lifecycle.authenticator_code')}
              <Input name="code" maxLength={80} autoComplete="one-time-code" required />
            </Label>
          )}
          <Button variant={action.name === 'archive' ? 'destructive' : 'default'} disabled={busy}>
            <Check data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.action.confirm')}
          </Button>
        </form>
      )}
    </AdminDialog>
  );
}
