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

export default function MemberCenterPage() {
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
      setError(e instanceof Error ? e.message : '操作失败。');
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
          <Panel title="部门联动" description="按部门（含子部门）筛选成员。">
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
                全部部门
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
          <Panel title="高级查询方案" description="保存或一键套用常用筛选条件。">
            <div className="mb-2 flex gap-2">
              <Input
                placeholder="新方案名称"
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
                  }, '查询方案已保存。')
                }
              >
                保存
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
                      }, '方案已删除。')
                    }
                  >
                    删
                  </Button>
                </div>
              ))}
            </div>
          </Panel>
        </div>

        <div className="lg:col-span-9">
          <Panel
            title={recycled ? '用户回收站' : '用户高级管理'}
            description="支持多部门、主管设置、批量转移、重置密码、在线状态与一键代登。"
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
                  {recycled ? '返回正常用户' : '回收站'}
                </Button>
                {canWrite && !recycled && selectedIds.length > 0 && (
                  <Button type="button" size="sm" onClick={() => setTransferOpen(true)}>
                    批量部门转移 ({selectedIds.length})
                  </Button>
                )}
              </div>
            }
          >
            <div className="mb-3 flex flex-wrap items-end gap-2">
              <PageSearch search={search} label="邮箱搜索" />
              <FieldSelect
                value={roleId}
                onChange={(e) => {
                  setRoleId(e.target.value);
                  setPage(1);
                }}
              >
                <FieldOption value="">全部角色</FieldOption>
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
                仅看主管
              </Button>
            </div>
            <RecordsTable
              resource={membersRes}
              name="用户"
              emptyText="暂无符合条件的成员。"
              headers={['选', '邮箱', '部门', '角色', '状态', '在线', '操作']}
              rows={membersRes.data?.items ?? []}
              render={(row) => [
                <FieldCheckbox
                  checked={selectedIds.includes(row.id)}
                  onChange={() => toggleSelect(row.id)}
                  disabled={row.owner}
                />,
                <div className="flex items-center gap-1">
                  <span>{row.email}</span>
                  {row.isManager && <Badge variant="secondary">主管</Badge>}
                  {row.owner && <Badge>所有者</Badge>}
                </div>,
                row.departmentNames.join('、') || '—',
                row.roles.map((r) => r.name).join('、') || '—',
                <Badge variant="outline">
                  {row.deletedAt ? `已删(${timestamp(row.deletedAt)})` : row.active ? '启用' : '停用'}
                </Badge>,
                <Badge variant={row.online ? 'default' : 'outline'}>{row.online ? '在线' : '离线'}</Badge>,
                <RowActions name={row.email}>
                  {row.owner && (
                    <DropdownMenuItem disabled>
                      所有者账号受保护，请在「用户管理」中交接所有者
                    </DropdownMenuItem>
                  )}
                  {!recycled && canWrite && !row.owner && (
                    <>
                      <DropdownMenuItem
                        onSelect={() => {
                          setDeptMember(row);
                          setDeptSelection(row.departmentIds);
                        }}
                      >
                        配置多部门
                      </DropdownMenuItem>
                      <DropdownMenuItem
                        onSelect={() =>
                          act(
                            () => updateMemberManager(base, row.id, !row.isManager),
                            row.isManager ? '已取消主管。' : '已设为部门主管。',
                          )
                        }
                      >
                        {row.isManager ? '取消主管' : '设为主管'}
                      </DropdownMenuItem>
                      {nav.owner && (
                        <DropdownMenuItem
                          onSelect={() => {
                            setResetMember(row);
                            setNewPassword('');
                          }}
                        >
                          重置密码
                        </DropdownMenuItem>
                      )}
                      {nav.owner && row.active && (
                        <DropdownMenuItem
                          onSelect={() =>
                            act(async () => {
                              await impersonateTenantMember(base, row.id);
                              location.reload();
                            }, '正在切换代登会话...')
                          }
                        >
                          一键登录（代登）
                        </DropdownMenuItem>
                      )}
                      <DropdownMenuItem
                        onSelect={() => act(() => recycleTenantMember(base, row.id), '已移入回收站。')}
                      >
                        移入回收站
                      </DropdownMenuItem>
                    </>
                  )}
                  {recycled && canWrite && (
                    <>
                      <DropdownMenuItem
                        onSelect={() => act(() => restoreTenantMember(base, row.id), '已从回收站恢复。')}
                      >
                        恢复成员
                      </DropdownMenuItem>
                      {nav.owner && (
                        <DropdownMenuItem onSelect={() => setPurgeMember(row)}>彻底删除</DropdownMenuItem>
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
        <AdminDialog title="批量部门转移" busy={busy} onClose={() => setTransferOpen(false)}>
          <Label>
            目标部门
            <FieldSelect value={transferTarget} onChange={(e) => setTransferTarget(e.target.value)}>
              <FieldOption value="">请选择部门</FieldOption>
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
              }, '批量部门转移完成。')
            }
          >
            确认转移
          </Button>
        </AdminDialog>
      )}

      {deptMember && (
        <AdminDialog
          title={`配置多部门 · ${deptMember.email}`}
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
              }, '多部门配置已保存。')
            }
          >
            保存多部门
          </Button>
        </AdminDialog>
      )}

      {resetMember && (
        <AdminDialog
          title={`重置密码 · ${resetMember.email}`}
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
              }, '成员密码已重置，其历史会话已全部失效。');
            }}
          >
            <Label>
              新密码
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
              确认重置
            </Button>
          </form>
        </AdminDialog>
      )}

      {purgeMember && (
        <ConfirmDialog
          title={`彻底删除成员「${purgeMember.email}」？`}
          description="彻底删除后将无法恢复该成员在本租户的归属记录。"
          busy={busy}
          error={error}
          onClose={() => setPurgeMember(null)}
          onConfirm={() =>
            act(async () => {
              await purgeTenantMember(base, purgeMember.id);
              setPurgeMember(null);
            }, '成员已彻底删除。')
          }
        />
      )}
    </div>
  );
}
