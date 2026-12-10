// 组合成员权限预览和租户所有权管理操作。
import { type FormEvent, useState } from 'react';
import { Pager, useTablePreferences, AdminDialog, Details, FetchState, RecordsTable } from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { type SecurityStatus, verifySecurityCode } from '@/features/auth/api';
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
    all: '全部',
    own: '本人',
    department: '本部门',
    subtree: '本部门及下级',
    custom: '指定部门',
    union: '有效角色范围的并集',
    none: '无',
  };

  function formatScope(s: InspectedScope | null | undefined) {
    if (!s?.allowed) return '无权限';
    const labels = new Map((org.data?.flatItems ?? []).map((row) => [row.id, row.name]));
    const groups = s.departments ?? [];
    const names = groups.map((id) => labels.get(id)).filter((v): v is string => Boolean(v));
    return [
      (s.mode && scopeLabels[s.mode]) || s.mode || '—',
      s.includesSelf ? '包含本人' : null,
      groups.length
        ? names.length === groups.length
          ? '部门：' + names.join('、')
          : `${groups.length} 个部门`
        : null,
    ]
      .filter(Boolean)
      .join(' · ');
  }

  return (
    <AdminDialog
      title={'有效权限 · ' + member.name}
      wide
      description="只读预览，不会切换成该用户。"
      onClose={onClose}
    >
      <FetchState resource={resource}>
        {data && (
          <>
            <p className="muted">
              {data.tenant} · {data.user.active ? (data.user.owner ? '所有者' : '已启用') : '已停用'}
            </p>
            <RecordsTable
              name="有效权限"
              headers={['模块', '读取来源', '写入来源', '菜单']}
              rows={data.modules}
              searchable={(m) => [m.label, m.key]}
              render={(m) => [
                m.label,
                m.read ? m.readSources.join('、') || '允许' : '无',
                m.write ? m.writeSources.join('、') || '允许' : '无',
                m.menuVisible ? '显示' : '隐藏',
              ]}
            />
            {data.dataScopes && (
              <>
                <h3>数据授权范围</h3>
                <Details
                  items={[
                    ['成员目录：读取', formatScope(data.dataScopes.directory?.read)],
                    ['文件：读取', formatScope(data.dataScopes.files?.read)],
                    ['文件：写入', formatScope(data.dataScopes.files?.write)],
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
      if (!status.recent) {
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
      title="租户所有者交接"
      description="只能选择已启用双重验证的成员。"
      busy={pending}
      onClose={onClose}
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {!done && (
        <Label>
          搜索成员邮箱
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
        <StatusAlert>已交接。原所有者现在是普通成员。</StatusAlert>
      ) : (
        <FetchState resource={resource}>
          {data && (
            <form onSubmit={submit}>
              <p>此操作会移交当前租户的所有者权限。</p>
              <Pager page={page} result={data} select={setPage} busy={resource.busy} />
              <Label>
                新所有者
                <FieldSelect name="memberId" required>
                  <FieldOption value="">请选择</FieldOption>
                  {data.items
                    .filter((x) => x.enrolled)
                    .map((x) => (
                      <FieldOption value={x.id} key={x.id}>
                        {x.email}
                      </FieldOption>
                    ))}
                </FieldSelect>
              </Label>
              {!status.recent && (
                <Label>
                  当前验证器验证码
                  <Input name="code" required autoComplete="one-time-code" />
                </Label>
              )}
              <Label className="check">
                <FieldCheckbox required />
                确认移交所有者权限
              </Label>
              <Button disabled={pending || !data.items.some((x) => x.enrolled)}>确认交接</Button>
            </form>
          )}
        </FetchState>
      )}
    </AdminDialog>
  );
}
