import { Check, Plus, Save, Shield, Trash2, UserMinus, UserPlus } from 'lucide-react';
import { useState } from 'react';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { usePageActions } from '@/shared/page-actions';
import { useTenantWorkspace } from '@/shared/workspace-context';
import { AdminDialog, Pager, Panel, RecordsTable } from '@/shared/admin';
import {
  ErrorAlert,
  FieldCheckbox,
  FieldOption,
  FieldSelect,
  StatusAlert,
} from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Badge } from '@/components/ui/badge';
import {
  addMembersToRole,
  addRoleGroup,
  fetchAllMembers,
  fetchAllRoles,
  fetchRoleGroups,
  fetchRoleMembers,
  removeMembersFromRole,
  removeRoleGroup,
  setRoleGroupAssignment,
  type IdNameItem,
} from './api';

export default function RoleGroupsPage() {
  const { base, editable, nav, t } = useTenantWorkspace();
  const can = usePageActions();
  const canWrite = Boolean(editable || nav.owner || can('write'));
  const [selectedRole, setSelectedRole] = useState<IdNameItem | null>(null);
  const [memberPage, setMemberPage] = useState(1);
  const [groupName, setGroupName] = useState('');
  const [assignGroupId, setAssignGroupId] = useState('');
  const [addOpen, setAddOpen] = useState(false);
  const [addUserIds, setAddUserIds] = useState<string[]>([]);
  const [removeUserIds, setRemoveUserIds] = useState<string[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const tenant = tenantFromBase(base);

  const groupsRes = useGeneratedResource(operationPath('listRoleGroups', { tenant }), (signal) =>
    fetchRoleGroups(base, signal),
  );
  const rolesRes = useGeneratedResource(
    operationPath('listAllRoles', { tenant }),
    (signal) => fetchAllRoles(base, signal),
    { staleTime: 30_000 },
  );
  const allMembersRes = useGeneratedResource(
    addOpen ? operationPath('listAllMembers', { tenant }) : null,
    (signal) => fetchAllMembers(base, signal),
    { staleTime: 30_000 },
  );
  const memberParams = { page: memberPage, pageSize: 20 };
  const roleMembersRes = useGeneratedResource(
    selectedRole ? operationPath('listRoleMembers', { tenant, id: selectedRole.id }, memberParams) : null,
    (signal) => fetchRoleMembers(base, selectedRole!.id, memberParams, signal),
  );

  const groups = groupsRes.data?.items ?? [];
  const roles = rolesRes.data?.items ?? [];

  async function act(fn: () => Promise<void>, msg: string) {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await fn();
      setNotice(msg);
      groupsRes.reload();
      roleMembersRes.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : t('tenancy.error.operation_failed'));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-4">
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      <div className="grid gap-4 lg:grid-cols-12">
        <div className="lg:col-span-5 space-y-4">
          <Panel title={t('tenancy.role_groups.title')} description={t('tenancy.role_groups.description')}>
            {canWrite && (
              <div className="mb-3 flex gap-2">
                <Input
                  placeholder={t('tenancy.role_groups.new_name')}
                  value={groupName}
                  onChange={(e) => setGroupName(e.target.value)}
                />
                <Button
                  type="button"
                  size="sm"
                  disabled={busy || !groupName.trim()}
                  onClick={() =>
                    act(async () => {
                      await addRoleGroup(base, { name: groupName.trim() });
                      setGroupName('');
                    }, t('tenancy.role_groups.created'))
                  }
                >
                  <Plus data-icon="inline-start" aria-hidden="true" />
                  {t('tenancy.role_groups.add_group')}
                </Button>
              </div>
            )}
            <div className="space-y-2">
              {groups.map((g) => (
                <div key={g.id} className="rounded border p-2">
                  <div className="flex items-center justify-between">
                    <span className="font-medium text-sm">{g.name}</span>
                    {canWrite && (
                      <Button
                        type="button"
                        size="sm"
                        variant="ghost"
                        onClick={() =>
                          act(() => removeRoleGroup(base, g.id), t('tenancy.role_groups.deleted'))
                        }
                      >
                        <Trash2 data-icon="inline-start" aria-hidden="true" />
                        {t('tenancy.action.delete')}
                      </Button>
                    )}
                  </div>
                  <div className="mt-1 flex flex-wrap gap-1">
                    {roles
                      .filter((r) => g.roleIds.includes(r.id))
                      .map((r) => (
                        <Button
                          key={r.id}
                          type="button"
                          size="sm"
                          variant={selectedRole?.id === r.id ? 'default' : 'outline'}
                          onClick={() => {
                            setSelectedRole(r);
                            setAssignGroupId(g.id);
                            setRemoveUserIds([]);
                            setMemberPage(1);
                          }}
                        >
                          <Shield data-icon="inline-start" aria-hidden="true" />
                          {r.name}
                        </Button>
                      ))}
                  </div>
                </div>
              ))}
              <div className="rounded border p-2">
                <div className="mb-1 text-xs text-muted-foreground">{t('tenancy.role_groups.all_roles')}</div>
                <div className="flex flex-wrap gap-1">
                  {roles.map((r) => (
                    <Button
                      key={r.id}
                      type="button"
                      size="sm"
                      variant={selectedRole?.id === r.id ? 'default' : 'outline'}
                      onClick={() => {
                        setSelectedRole(r);
                        setRemoveUserIds([]);
                        setMemberPage(1);
                      }}
                    >
                      <Shield data-icon="inline-start" aria-hidden="true" />
                      {r.name}
                    </Button>
                  ))}
                </div>
              </div>
            </div>
          </Panel>
        </div>

        <div className="lg:col-span-7">
          <Panel
            title={
              selectedRole
                ? t('tenancy.role_groups.members_title', { name: selectedRole.name })
                : t('tenancy.role_groups.members_title_empty')
            }
            description={t('tenancy.role_groups.members_description')}
            action={
              selectedRole &&
              canWrite && (
                <div className="flex flex-wrap gap-2">
                  <Button
                    type="button"
                    size="sm"
                    onClick={() => {
                      setAddUserIds([]);
                      setAddOpen(true);
                    }}
                  >
                    <UserPlus data-icon="inline-start" aria-hidden="true" />
                    {t('tenancy.role_groups.add_members')}
                  </Button>
                  {removeUserIds.length > 0 && (
                    <Button
                      type="button"
                      size="sm"
                      variant="destructive"
                      disabled={busy}
                      onClick={() =>
                        act(async () => {
                          await removeMembersFromRole(base, selectedRole.id, { userIds: removeUserIds });
                          setRemoveUserIds([]);
                        }, t('tenancy.role_groups.members_removed'))
                      }
                    >
                      <UserMinus data-icon="inline-start" aria-hidden="true" />
                      {t('tenancy.role_groups.remove_members_count', { count: String(removeUserIds.length) })}
                    </Button>
                  )}
                </div>
              )
            }
          >
            {selectedRole ? (
              <>
                {canWrite && (
                  <div className="mb-3 flex items-end gap-2">
                    <Label className="flex-1">
                      {t('tenancy.role_groups.group_label')}
                      <FieldSelect value={assignGroupId} onChange={(e) => setAssignGroupId(e.target.value)}>
                        <FieldOption value="">{t('tenancy.role_groups.ungrouped')}</FieldOption>
                        {groups.map((g) => (
                          <FieldOption key={g.id} value={g.id}>
                            {g.name}
                          </FieldOption>
                        ))}
                      </FieldSelect>
                    </Label>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() =>
                        act(
                          () =>
                            setRoleGroupAssignment(base, selectedRole.id, {
                              groupId: assignGroupId || null,
                            }),
                          t('tenancy.role_groups.updated'),
                        )
                      }
                    >
                      <Save data-icon="inline-start" aria-hidden="true" />
                      {t('tenancy.role_groups.save_group')}
                    </Button>
                  </div>
                )}
                <RecordsTable
                  resource={roleMembersRes}
                  name={t('tenancy.role_groups.members')}
                  emptyText={t('tenancy.role_groups.no_members')}
                  headers={[
                    t('tenancy.role_groups.select'),
                    t('tenancy.field.email'),
                    t('tenancy.field.department'),
                    t('tenancy.field.status'),
                  ]}
                  rows={roleMembersRes.data?.items ?? []}
                  render={(row) => [
                    <FieldCheckbox
                      checked={removeUserIds.includes(row.id)}
                      onChange={(e) =>
                        setRemoveUserIds((prev) =>
                          e.target.checked ? [...prev, row.id] : prev.filter((x) => x !== row.id),
                        )
                      }
                    />,
                    row.email,
                    row.departmentName || '—',
                    <Badge variant="outline">
                      {row.active ? t('tenancy.status.enabled') : t('tenancy.status.disabled')}
                    </Badge>,
                  ]}
                />
                {roleMembersRes.data && (
                  <Pager
                    page={memberPage}
                    result={roleMembersRes.data}
                    select={setMemberPage}
                    busy={roleMembersRes.busy}
                  />
                )}
              </>
            ) : (
              <p className="text-sm text-muted-foreground">{t('tenancy.role_groups.select_role_hint')}</p>
            )}
          </Panel>
        </div>
      </div>

      {addOpen && selectedRole && (
        <AdminDialog
          title={t('tenancy.role_groups.add_to_role_title', { name: selectedRole.name })}
          busy={busy}
          onClose={() => setAddOpen(false)}
        >
          <div className="relative max-h-72 space-y-2 overflow-y-auto">
            {(allMembersRes.data?.items ?? []).map((m) => (
              <Label key={m.id} className="check relative flex items-center gap-2 text-sm">
                <FieldCheckbox
                  checked={addUserIds.includes(m.id)}
                  onChange={(e) =>
                    setAddUserIds((prev) =>
                      e.target.checked ? [...prev, m.id] : prev.filter((x) => x !== m.id),
                    )
                  }
                />
                <span>{m.email}</span>
              </Label>
            ))}
          </div>
          <Button
            type="button"
            className="mt-4"
            disabled={busy || addUserIds.length === 0}
            onClick={() =>
              act(async () => {
                await addMembersToRole(base, selectedRole.id, { userIds: addUserIds });
                setAddOpen(false);
                setAddUserIds([]);
              }, t('tenancy.role_groups.members_added'))
            }
          >
            <Check data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.role_groups.confirm_add_count', { count: String(addUserIds.length) })}
          </Button>
        </AdminDialog>
      )}
    </div>
  );
}
