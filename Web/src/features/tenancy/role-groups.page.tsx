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
  const { base, editable, nav } = useTenantWorkspace();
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
      setError(e instanceof Error ? e.message : '操作失败。');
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
          <Panel title="角色分组" description="维护角色分组并按角色联动查看成员。">
            {canWrite && (
              <div className="mb-3 flex gap-2">
                <Input
                  placeholder="新角色分组名称"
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
                    }, '角色分组已创建。')
                  }
                >
                  新增分组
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
                        onClick={() => act(() => removeRoleGroup(base, g.id), '角色分组已删除。')}
                      >
                        删除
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
                          {r.name}
                        </Button>
                      ))}
                  </div>
                </div>
              ))}
              <div className="rounded border p-2">
                <div className="mb-1 text-xs text-muted-foreground">全部角色</div>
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
            title={selectedRole ? `角色成员联动 · ${selectedRole.name}` : '角色成员联动'}
            description="选择左侧角色后可批量添加或移除员工，并调整角色所属分组。"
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
                    批量添加员工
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
                        }, '已批量移除角色成员。')
                      }
                    >
                      批量移除 ({removeUserIds.length})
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
                      所属角色分组
                      <FieldSelect value={assignGroupId} onChange={(e) => setAssignGroupId(e.target.value)}>
                        <FieldOption value="">未分组</FieldOption>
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
                          '角色分组已更新。',
                        )
                      }
                    >
                      保存分组
                    </Button>
                  </div>
                )}
                <RecordsTable
                  resource={roleMembersRes}
                  name="角色成员"
                  emptyText="该角色下暂无成员。"
                  headers={['选', '邮箱', '部门', '状态']}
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
                    <Badge variant="outline">{row.active ? '启用' : '停用'}</Badge>,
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
              <p className="text-sm text-muted-foreground">请在左侧点击一个角色以查看和管理其关联员工。</p>
            )}
          </Panel>
        </div>
      </div>

      {addOpen && selectedRole && (
        <AdminDialog
          title={`批量添加员工到「${selectedRole.name}」`}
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
              }, '已批量添加成员到角色。')
            }
          >
            确认添加 ({addUserIds.length})
          </Button>
        </AdminDialog>
      )}
    </div>
  );
}
