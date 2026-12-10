// 租户生命周期的查看与执行操作弹窗组件。
import { type FormEvent, useEffect, useState } from 'react';
import { AdminDialog, Details, FetchState, timestamp } from '@/shared/admin';
import type { Resource } from '@/shared/api/query';
import { Label } from '@/components/ui/label';
import { ErrorAlert, FieldCheckbox, FieldOption, FieldSelect } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import type {
  ResponseTenantLifecycleResult,
  ResponseTenantLink,
  ResponseTenantPackageOptionListItemsItem,
} from './api';

export const lifecycleStates: Record<string, string> = {
  active: '正常',
  suspended: '停用',
  invited: '待认领',
  claimed: '待完成验证',
  archived: '已归档',
  expired: '已到期',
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
  invite: '生成租户入驻邀请',
  direct: '为现有负责人直接创建租户',
  basic: '编辑租户资料',
  plan: '编辑租户套餐',
  archive: '归档租户',
  restore: '恢复租户',
  reissue: '重新生成邀请',
  export: '导出租户元数据',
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
        租户套餐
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
              {`${pkg.name} (${pkg.code}) · 上限 ${pkg.maxMembers ?? '不限'}`}
            </FieldOption>
          ))}
          {row?.plan && !hasCurrent && (
            <FieldOption key="current" value={row.plan}>
              {`${row.plan}（当前套餐）`}
            </FieldOption>
          )}
          {packages.length === 0 && !row?.plan && (
            <FieldOption key="standard" value="standard">
              standard（默认不限菜单）
            </FieldOption>
          )}
        </FieldSelect>
      </Label>
      <Label>
        成员上限（留空不限）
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
        到期时间（本地时间，留空不限）
        <Input name="expiresAt" type="datetime-local" defaultValue={localDate(row?.expiresAt)} />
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
  const row = detail.data;
  return (
    <AdminDialog title="查看租户" wide onClose={onClose}>
      <FetchState resource={detail}>
        {row && (
          <>
            <Details
              items={[
                ['名称', row.name],
                ['租户标识', row.tenant],
                ['状态', lifecycleStates[row.state] || row.state],
                ['套餐', row.plan],
                ['已占席位（含停用成员）', `${row.memberCount} / ${row.maxMembers ?? '不限'}`],
                ['到期时间', timestamp(row.expiresAt)],
                ['归档时间', timestamp(row.archivedAt)],
                ['入驻邀请到期', timestamp(row.inviteExpiresAt)],
              ]}
            />
            <div className="actions mt-4">
              {row.state !== 'archived' && (
                <Button type="button" variant="outline" onClick={() => onBegin('plan', row)}>
                  编辑套餐
                </Button>
              )}
              {['active', 'suspended'].includes(row.state) && (
                <Button type="button" variant="outline" onClick={() => onBegin('basic', row)}>
                  编辑资料
                </Button>
              )}
              {row.state === 'archived' ? (
                <Button type="button" variant="outline" onClick={() => onBegin('restore', row)}>
                  恢复租户
                </Button>
              ) : (
                <Button type="button" variant="outline" onClick={() => onBegin('archive', row)}>
                  归档租户
                </Button>
              )}
              {['invited', 'claimed'].includes(row.state) && (
                <Button type="button" variant="outline" onClick={() => onBegin('reissue', row)}>
                  重发入驻链接
                </Button>
              )}
              <Button type="button" variant="outline" onClick={() => onBegin('export', row)}>
                导出元数据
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
  return (
    <AdminDialog title={lifecycleActionNames[action.name]} busy={busy} onClose={onClose}>
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {link ? (
        <>
          <p>请仅将链接交给指定负责人。系统不会自动发送。</p>
          <Label>
            入驻链接
            <Input readOnly value={location.origin + link.path} onFocus={(e) => e.target.select()} />
          </Label>
          <p>到期：{timestamp(link.inviteExpiresAt)}</p>
        </>
      ) : (
        <form key={action.name} onSubmit={onSubmit}>
          {['invite', 'direct'].includes(action.name) && (
            <>
              <Label>
                租户标识
                <Input name="slug" required pattern="[a-z0-9][a-z0-9\-]{0,39}" />
              </Label>
              <Label>
                租户名称
                <Input name="name" required maxLength={120} />
              </Label>
              <Label>
                {action.name === 'direct' ? '现有已启用 MFA 的负责人邮箱' : '指定负责人邮箱'}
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
                租户名称
                <Input name="name" maxLength={120} required defaultValue={action.source?.name} />
              </Label>
              <Label className="check">
                <FieldCheckbox name="active" defaultChecked={action.source?.state === 'active'} />
                启用租户
              </Label>
            </>
          )}
          {['archive', 'restore'].includes(action.name) && (
            <Label>
              请输入租户标识「{action.source?.tenant}」以确认
              <Input name="confirmation" required maxLength={40} />
            </Label>
          )}
          {action.name === 'reissue' && <p>重新生成后，旧链接立即失效。</p>}
          {action.name === 'export' && <p>仅导出结构与配置键等元数据，不含文件内容、账号邮箱或配置值。</p>}
          {!recentMfa && (
            <Label>
              验证器验证码
              <Input name="code" maxLength={80} autoComplete="one-time-code" required />
            </Label>
          )}
          <Button variant={action.name === 'archive' ? 'destructive' : 'default'} disabled={busy}>
            确认
          </Button>
        </form>
      )}
    </AdminDialog>
  );
}
