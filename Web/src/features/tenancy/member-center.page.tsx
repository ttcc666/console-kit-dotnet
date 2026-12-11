import { useState } from 'react';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { usePageActions } from '@/shared/page-actions';
import { useTenantWorkspace, useWorkspace } from '@/shared/workspace-context';
import {
  AdminDialog,
  ConfirmDialog,
  Pager,
  PageSearch,
  Panel,
  RecordsTable,
  RowActions,
  timestamp,
  usePageSearch,
} from '@/shared/admin';
import {
  ErrorAlert,
  FieldCheckbox,
  FieldOption,
  FieldSelect,
  StatusAlert,
} from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Badge } from '@/components/ui/badge';
import {
  fetchEnhancedMembers,
  fetchMemberEditOptions,
  fetchOrgTree,
  fetchSavedQueries,
  impersonateTenantMember,
  purgeTenantMember,
  recycleTenantMember,
  removeSavedQuery,
  resetMemberPasswordByAdmin,
  restoreTenantMember,
  saveQueryPreset,
  transferTenantMembersDepartment,
  updateMemberDepartments,
  updateMemberManager,
  type EnhancedMemberItem,
  type ListEnhancedMembersParams,
} from './api';
import { useTenancyT } from './localization';

export default function MemberCenterPage() {
  const t = useTenancyT();
  const { base, editable, nav } = useTenantWorkspace();
  const { session } = useWorkspace();
  const minPassword = session.runtimeOptions?.passwordMinLength ?? 8;
  const maxPassword = session.runtimeOptions?.passwordMaxLength ?? 20;
  const can = usePageActions();
  const canWrite = Boolean(editable || nav.owner || can('write'));
  const [page, setPage] = useState(1);
  const [departmentId, setDepartmentId] = useState('');
  const [roleId, setRoleId] = useState('');
  const [managerOnly, setManagerOnly] = useState(false);
  const [recycled, setRecycled] = useState(false);
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [presetName, setPresetName] = useState('');
  const [transferOpen, setTransferOpen] = useState(false);
  const [transferTarget, setTransferTarget] = useState('');
  const [deptMember, setDeptMember] = useState<EnhancedMemberItem | null>(null);
  const [deptSelection, setDeptSelection] = useState<string[]>([]);
  const [resetMember, setResetMember] = useState<EnhancedMemberItem | null>(null);
  const [newPassword, setNewPassword] = useState('');
  const [purgeMember, setPurgeMember] = useState<EnhancedMemberItem | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const search = usePageSearch(page, setPage);
  const tenant = tenantFromBase(base);

  const orgTree = useGeneratedResource(
    operationPath('getOrgTree', { tenant }),
    (signal) => fetchOrgTree(base, signal),
    { staleTime: 30_000 },
  );
  const optionsRes = useGeneratedResource(
    operationPath('getMemberEditOptions', { tenant }),
    (signal) => fetchMemberEditOptions(base, signal),
    { staleTime: 30_000 },
  );
  const savedQueries = useGeneratedResource(
    operationPath('listSavedQueries', { tenant }, { scope: 'members' }),
    (signal) => fetchSavedQueries(base, 'members', signal),
  );

  const memberParams: ListEnhancedMembersParams = {
    ...search.params,
    ...(departmentId ? { departmentId } : {}),
    ...(roleId ? { roleId } : {}),
    ...(managerOnly ? { managerOnly: true } : {}),
    ...(recycled ? { recycled: true } : {}),
  };

  const membersRes = useGeneratedResource(
    operationPath('listEnhancedMembers', { tenant }, memberParams),
    (signal) => fetchEnhancedMembers(base, memberParams, signal),
  );

  const departments = orgTree.data?.flatItems ?? [];
  const roles = optionsRes.data?.roles ?? [];

  async function act(fn: () => Promise<void>, msg: string) {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await fn();
      setNotice(msg);
      membersRes.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : t('error.operation_failed'));
    } finally {
      setBusy(false);
    }
  }

  function toggleSelect(id: string) {
    setSelectedIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]));
  }

  function applyPreset(filtersJson: string) {
    try {
      const f = JSON.parse(filtersJson);
      setDepartmentId(f.departmentId || '');
      setRoleId(f.roleId || '');
      setManagerOnly(!!f.managerOnly);
      setRecycled(!!f.recycled);
      setPage(1);
    } catch {}
  }

  return (
    <div className="space-y-4">
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      <div className="grid gap-4 lg:grid-cols-12">
        <div className="lg:col-span-3 space-y-4">
          <Panel
            title={t('members.department_filter')}
            description={t('members.department_filter_description')}
          >
            <div className="flex flex-col gap-1">
              <Button
                type="button"
                size="sm"
                variant={departmentId === '' ? 'default' : 'ghost'}
                className="justify-start"
                onClick={() => {
                  setDepartmentId('');
                  setPage(1);
                }}
              >
                {t('members.all_departments')}
              </Button>
              {departments.map((d) => (
                <Button
                  key={d.id}
                  type="button"
                  size="sm"
                  variant={departmentId === d.id ? 'default' : 'ghost'}
                  className="justify-start"
                  onClick={() => {
                    setDepartmentId(d.id);
                    setPage(1);
                  }}
                >
                  {d.name}
                </Button>
              ))}
            </div>
          </Panel>
          <Panel title={t('members.saved_queries')} description={t('members.saved_queries_description')}>
            <div className="mb-2 flex gap-2">
              <Input
                placeholder={t('members.new_query_name')}
                value={presetName}
                onChange={(e) => setPresetName(e.target.value)}
              />
              <Button
                type="button"
                size="sm"
                disabled={busy || !presetName.trim()}
                onClick={() =>
                  act(async () => {
                    await saveQueryPreset(base, {
                      scope: 'members',
                      name: presetName.trim(),
                      filtersJson: JSON.stringify({ departmentId, roleId, managerOnly, recycled }),
                    });
                    setPresetName('');
                    savedQueries.reload();
                  }, t('members.query_saved'))
                }
              >
                {t('action.save')}
              </Button>
            </div>
            <div className="space-y-1">
              {(savedQueries.data?.items ?? []).map((q) => (
                <div key={q.id} className="flex items-center justify-between gap-2 text-sm">
                  <Button type="button" size="sm" variant="ghost" onClick={() => applyPreset(q.filtersJson)}>
                    {q.name}
                  </Button>
                  <Button
                    type="button"
                    size="sm"
                    variant="ghost"
                    onClick={() =>
                      act(async () => {
                        await removeSavedQuery(base, q.id);
                        savedQueries.reload();
                      }, t('members.query_deleted'))
                    }
                  >
                    {t('action.delete')}
                  </Button>
                </div>
              ))}
            </div>
          </Panel>
        </div>

        <div className="lg:col-span-9">
          <Panel
            title={recycled ? t('members.recycle_bin') : t('members.advanced_title')}
            description={t('members.advanced_description')}
            action={
              <div className="flex flex-wrap gap-2">
                <Button
                  type="button"
                  size="sm"
                  variant={recycled ? 'default' : 'outline'}
                  onClick={() => {
                    setRecycled((v) => !v);
                    setSelectedIds([]);
                    setPage(1);
                  }}
                >
                  {recycled ? t('members.back_to_users') : t('members.recycle_bin')}
                </Button>
                {canWrite && !recycled && selectedIds.length > 0 && (
                  <Button type="button" size="sm" onClick={() => setTransferOpen(true)}>
                    {t('members.transfer_departments_count', { count: String(selectedIds.length) })}
                  </Button>
                )}
              </div>
            }
          >
            <div className="mb-3 flex flex-wrap items-end gap-2">
              <PageSearch search={search} label={t('members.search_email')} />
              <FieldSelect
                value={roleId}
                onChange={(e) => {
                  setRoleId(e.target.value);
                  setPage(1);
                }}
              >
                <FieldOption value="">{t('members.all_roles')}</FieldOption>
                {roles.map((r) => (
                  <FieldOption key={r.id} value={r.id}>
                    {r.name}
                  </FieldOption>
                ))}
              </FieldSelect>
              <Button
                type="button"
                size="sm"
                variant={managerOnly ? 'default' : 'outline'}
                onClick={() => {
                  setManagerOnly((v) => !v);
                  setPage(1);
                }}
              >
                {t('members.managers_only')}
              </Button>
            </div>
            <RecordsTable
              resource={membersRes}
              name={t('members.name')}
              emptyText={t('members.empty')}
              headers={[
                t('members.select'),
                t('field.email'),
                t('field.department'),
                t('field.role'),
                t('field.status'),
                t('members.online'),
                t('field.actions'),
              ]}
              rows={membersRes.data?.items ?? []}
              render={(row) => [
                <FieldCheckbox
                  checked={selectedIds.includes(row.id)}
                  onChange={() => toggleSelect(row.id)}
                  disabled={row.owner}
                />,
                <div className="flex items-center gap-1">
                  <span>{row.email}</span>
                  {row.isManager && <Badge variant="secondary">{t('members.manager')}</Badge>}
                  {row.owner && <Badge>{t('role.owner')}</Badge>}
                </div>,
                row.departmentNames.join('、') || '—',
                row.roles.map((r) => r.name).join('、') || '—',
                <Badge variant="outline">
                  {row.deletedAt
                    ? t('members.deleted_at', { at: timestamp(row.deletedAt) })
                    : row.active
                      ? t('status.enabled')
                      : t('status.disabled')}
                </Badge>,
                <Badge variant={row.online ? 'default' : 'outline'}>
                  {row.online ? t('status.online') : t('status.offline')}
                </Badge>,
                <RowActions name={row.email}>
                  {row.owner && <DropdownMenuItem disabled>{t('members.owner_protected')}</DropdownMenuItem>}
                  {!recycled && canWrite && !row.owner && (
                    <>
                      <DropdownMenuItem
                        onSelect={() => {
                          setDeptMember(row);
                          setDeptSelection(row.departmentIds);
                        }}
                      >
                        {t('members.configure_departments')}
                      </DropdownMenuItem>
                      <DropdownMenuItem
                        onSelect={() =>
                          act(
                            () => updateMemberManager(base, row.id, !row.isManager),
                            row.isManager ? t('members.manager_removed') : t('members.manager_set'),
                          )
                        }
                      >
                        {row.isManager ? t('members.remove_manager') : t('members.set_manager')}
                      </DropdownMenuItem>
                      {nav.owner && (
                        <DropdownMenuItem
                          onSelect={() => {
                            setResetMember(row);
                            setNewPassword('');
                          }}
                        >
                          {t('members.reset_password')}
                        </DropdownMenuItem>
                      )}
                      {nav.owner && row.active && (
                        <DropdownMenuItem
                          onSelect={() =>
                            act(async () => {
                              await impersonateTenantMember(base, row.id);
                              location.reload();
                            }, t('members.impersonating'))
                          }
                        >
                          {t('members.impersonate')}
                        </DropdownMenuItem>
                      )}
                      <DropdownMenuItem
                        onSelect={() => act(() => recycleTenantMember(base, row.id), t('members.recycled'))}
                      >
                        {t('members.move_to_recycle_bin')}
                      </DropdownMenuItem>
                    </>
                  )}
                  {recycled && canWrite && (
                    <>
                      <DropdownMenuItem
                        onSelect={() => act(() => restoreTenantMember(base, row.id), t('members.restored'))}
                      >
                        {t('members.restore')}
                      </DropdownMenuItem>
                      {nav.owner && (
                        <DropdownMenuItem onSelect={() => setPurgeMember(row)}>
                          {t('members.purge')}
                        </DropdownMenuItem>
                      )}
                    </>
                  )}
                </RowActions>,
              ]}
            />
            {membersRes.data && (
              <Pager page={page} result={membersRes.data} select={setPage} busy={membersRes.busy} />
            )}
          </Panel>
        </div>
      </div>

      {transferOpen && (
        <AdminDialog
          title={t('members.transfer_departments')}
          busy={busy}
          onClose={() => setTransferOpen(false)}
        >
          <Label>
            {t('members.target_department')}
            <FieldSelect value={transferTarget} onChange={(e) => setTransferTarget(e.target.value)}>
              <FieldOption value="">{t('members.select_department')}</FieldOption>
              {departments.map((d) => (
                <FieldOption key={d.id} value={d.id}>
                  {d.name}
                </FieldOption>
              ))}
            </FieldSelect>
          </Label>
          <Button
            type="button"
            className="mt-3"
            disabled={busy || !transferTarget}
            onClick={() =>
              act(async () => {
                await transferTenantMembersDepartment(base, {
                  userIds: selectedIds,
                  targetDepartmentId: transferTarget,
                });
                setSelectedIds([]);
                setTransferOpen(false);
              }, t('members.transfer_completed'))
            }
          >
            {t('members.confirm_transfer')}
          </Button>
        </AdminDialog>
      )}

      {deptMember && (
        <AdminDialog
          title={t('members.configure_departments_title', { email: deptMember.email })}
          busy={busy}
          onClose={() => setDeptMember(null)}
        >
          <div className="relative space-y-2">
            {departments.map((d) => (
              <Label key={d.id} className="check relative flex items-center gap-2 text-sm">
                <FieldCheckbox
                  checked={deptSelection.includes(d.id)}
                  onChange={(e) =>
                    setDeptSelection((prev) =>
                      e.target.checked ? [...prev, d.id] : prev.filter((x) => x !== d.id),
                    )
                  }
                />
                {d.name}
              </Label>
            ))}
          </div>
          <Button
            type="button"
            className="mt-4"
            disabled={busy}
            onClick={() =>
              act(async () => {
                await updateMemberDepartments(base, deptMember.id, {
                  departmentIds: deptSelection,
                  primaryDepartmentId: deptSelection[0] ?? null,
                });
                setDeptMember(null);
              }, t('members.departments_saved'))
            }
          >
            {t('members.save_departments')}
          </Button>
        </AdminDialog>
      )}

      {resetMember && (
        <AdminDialog
          title={t('members.reset_password_title', { email: resetMember.email })}
          busy={busy}
          onClose={() => setResetMember(null)}
        >
          <form
            onSubmit={(e) => {
              e.preventDefault();
              act(async () => {
                await resetMemberPasswordByAdmin(base, resetMember.id, { newPassword });
                setResetMember(null);
                setNewPassword('');
              }, t('members.password_reset'));
            }}
          >
            <Label>
              {t('members.new_password')}
              <Input
                type="password"
                required
                minLength={minPassword}
                maxLength={maxPassword}
                value={newPassword}
                onChange={(e) => setNewPassword(e.target.value)}
              />
            </Label>
            <Button type="submit" className="mt-3" disabled={busy}>
              {t('members.confirm_reset')}
            </Button>
          </form>
        </AdminDialog>
      )}

      {purgeMember && (
        <ConfirmDialog
          title={t('members.purge_title', { email: purgeMember.email })}
          description={t('members.purge_description')}
          busy={busy}
          error={error}
          onClose={() => setPurgeMember(null)}
          onConfirm={() =>
            act(async () => {
              await purgeTenantMember(base, purgeMember.id);
              setPurgeMember(null);
            }, t('members.purged'))
          }
        />
      )}
    </div>
  );
}
