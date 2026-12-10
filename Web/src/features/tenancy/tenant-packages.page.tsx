import { useState } from 'react';
import {
  AdminDialog,
  ConfirmDialog,
  Pager,
  PageSearch,
  Panel,
  RecordsTable,
  RowActions,
  usePageSearch,
} from '@/shared/admin';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { ErrorAlert, FieldCheckbox, StatusAlert } from '@/components/console-fields';
import { normalizeTree, type MenuTreeNode } from '@/shared/tree';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Badge } from '@/components/ui/badge';
import {
  bindPackageTenants,
  fetchAllTenants,
  fetchTenantMenuTemplate,
  fetchTenantPackages,
  removeTenantPackage,
  saveTenantPackage,
  unbindPackageTenants,
  type TenantPackageItem,
} from './api';

type PackageDraft = {
  id?: string;
  code: string;
  name: string;
  description: string;
  maxMembers: string;
  menuNodeIds: string[];
  tenantIds: string[];
  enabled: boolean;
  syncBoundMaxMembers: boolean;
  isNew: boolean;
};

export default function TenantPackagesPage() {
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const [editor, setEditor] = useState<PackageDraft | null>(null);
  const [bindPkg, setBindPkg] = useState<TenantPackageItem | null>(null);
  const [selectedTenants, setSelectedTenants] = useState<string[]>([]);
  const [removing, setRemoving] = useState<TenantPackageItem | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const resource = useGeneratedResource(
    operationPath('listTenantPackages', undefined, search.params),
    (signal) => fetchTenantPackages(search.params, signal),
  );
  const tenantsRes = useGeneratedResource(
    bindPkg ? operationPath('listAllTenants') : null,
    (signal) => fetchAllTenants(signal),
    { staleTime: 30_000 },
  );
  const menuTemplateRes = useGeneratedResource(
    editor ? operationPath('getTenantMenuTemplate') : null,
    (signal) => fetchTenantMenuTemplate(signal),
    { staleTime: 30_000 },
  );

  async function act(fn: () => Promise<void>, msg: string) {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await fn();
      setNotice(msg);
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : '操作失败。');
    } finally {
      setBusy(false);
    }
  }

  function flattenMenu(
    nodes: MenuTreeNode[],
    depth = 0,
  ): { id: string; label: string; kind: string; depth: number }[] {
    return nodes.flatMap((n) => [
      { id: n.id, label: String(n.label ?? ''), kind: String(n.kind ?? 'menu'), depth },
      ...flattenMenu(n.children, depth + 1),
    ]);
  }
  const menuTreeNodes = flattenMenu(normalizeTree(menuTemplateRes.data?.items).roots);

  return (
    <Panel
      title="租户套餐"
      description="管理租户套餐及其菜单权限，支持批量添加或移除套餐企业。"
      action={
        <Button
          type="button"
          onClick={() => {
            setError('');
            setEditor({
              code: '',
              name: '',
              description: '',
              maxMembers: '',
              menuNodeIds: [],
              tenantIds: [],
              enabled: true,
              syncBoundMaxMembers: false,
              isNew: true,
            });
          }}
        >
          新增套餐
        </Button>
      }
    >
      {error && !editor && !bindPkg && !removing && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}

      <RecordsTable
        toolbar={<PageSearch search={search} label="套餐名称或编码" />}
        resource={resource}
        name="租户套餐"
        emptyText="暂无租户套餐。"
        headers={['名称', '编码', '成员上限', '已选菜单数', '绑定企业数', '状态', '操作']}
        rows={resource.data?.items ?? []}
        render={(row) => [
          row.name,
          row.code,
          row.maxMembers ?? '不限',
          row.menuNodeIds.length,
          row.tenantIds.length,
          <Badge variant="outline">{row.enabled ? '启用' : '停用'}</Badge>,
          <RowActions name={row.name}>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setEditor({
                  ...row,
                  description: row.description ?? '',
                  maxMembers: row.maxMembers == null ? '' : String(row.maxMembers),
                  syncBoundMaxMembers: false,
                  isNew: false,
                });
              }}
            >
              编辑与菜单权限
            </DropdownMenuItem>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setBindPkg(row);
                setSelectedTenants(row.tenantIds);
              }}
            >
              管理套餐企业
            </DropdownMenuItem>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setRemoving(row);
              }}
            >
              删除套餐
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />}

      {editor && (
        <AdminDialog
          title={editor.isNew ? '新增租户套餐' : '编辑租户套餐'}
          wide
          busy={busy}
          onClose={() => setEditor(null)}
        >
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <form
            className="space-y-3"
            onSubmit={(e) => {
              e.preventDefault();
              const body = {
                code: editor.code,
                name: editor.name,
                description: editor.description || '',
                maxMembers: editor.maxMembers === '' ? null : Number(editor.maxMembers),
                menuNodeIds: editor.menuNodeIds,
                enabled: editor.enabled,
                ...(editor.isNew ? {} : { syncBoundMaxMembers: editor.syncBoundMaxMembers }),
              };
              act(
                async () => {
                  await saveTenantPackage(editor.isNew ? null : (editor.id ?? null), body);
                  setEditor(null);
                },
                editor.isNew ? '租户套餐已创建。' : '租户套餐已更新。',
              );
            }}
          >
            <div className="grid gap-3 sm:grid-cols-2">
              <Label>
                套餐编码
                <Input
                  required
                  maxLength={40}
                  value={editor.code}
                  onChange={(e) => setEditor({ ...editor, code: e.target.value })}
                />
              </Label>
              <Label>
                套餐名称
                <Input
                  required
                  maxLength={100}
                  value={editor.name}
                  onChange={(e) => setEditor({ ...editor, name: e.target.value })}
                />
              </Label>
              <Label>
                成员上限（留空不限）
                <Input
                  type="number"
                  min={1}
                  max={100000}
                  value={editor.maxMembers}
                  onChange={(e) => setEditor({ ...editor, maxMembers: e.target.value })}
                />
              </Label>
              <Label>
                说明
                <Input
                  maxLength={240}
                  value={editor.description ?? ''}
                  onChange={(e) => setEditor({ ...editor, description: e.target.value })}
                />
              </Label>
            </div>
            <div>
              <div className="mb-1 flex items-center justify-between text-sm font-medium">
                <span>套餐菜单权限（已选 {editor.menuNodeIds.length} 项）</span>
                <div className="flex gap-1">
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => setEditor({ ...editor, menuNodeIds: menuTreeNodes.map((n) => n.id) })}
                  >
                    全选
                  </Button>
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => setEditor({ ...editor, menuNodeIds: [] })}
                  >
                    清空
                  </Button>
                </div>
              </div>
              <div className="relative max-h-56 space-y-1 overflow-y-auto rounded border p-2">
                {menuTreeNodes.map((node) => (
                  <Label
                    key={node.id}
                    className="check relative flex items-center gap-2 py-0.5 text-sm"
                    style={{ paddingInlineStart: node.depth * 16 }}
                  >
                    <FieldCheckbox
                      checked={editor.menuNodeIds.includes(node.id)}
                      onChange={(e) =>
                        setEditor({
                          ...editor,
                          menuNodeIds: e.target.checked
                            ? [...editor.menuNodeIds, node.id]
                            : editor.menuNodeIds.filter((x) => x !== node.id),
                        })
                      }
                    />
                    <span>{node.label}</span>
                    <Badge variant="outline" className="text-[10px]">
                      {node.kind === 'directory' ? '目录' : node.kind === 'button' ? '按钮' : '菜单'}
                    </Badge>
                  </Label>
                ))}
              </div>
            </div>
            <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
              <div className="flex flex-wrap items-center gap-4">
                <Label className="check relative">
                  <FieldCheckbox
                    checked={editor.enabled}
                    onChange={(e) => setEditor({ ...editor, enabled: e.target.checked })}
                  />
                  已启用
                </Label>
                {!editor.isNew && editor.tenantIds.length > 0 && (
                  <Label className="check relative">
                    <FieldCheckbox
                      checked={editor.syncBoundMaxMembers}
                      onChange={(e) => setEditor({ ...editor, syncBoundMaxMembers: e.target.checked })}
                    />
                    同步更新已绑定企业（{editor.tenantIds.length} 家）的成员上限
                  </Label>
                )}
              </div>
              <Button type="submit" disabled={busy}>
                保存
              </Button>
            </div>
          </form>
        </AdminDialog>
      )}

      {bindPkg && (
        <AdminDialog title={`管理套餐企业 · ${bindPkg.name}`} busy={busy} onClose={() => setBindPkg(null)}>
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <div className="relative max-h-64 space-y-2 overflow-y-auto rounded border p-2">
            {(tenantsRes.data?.items ?? []).map((t) => (
              <Label key={t.id} className="check relative flex items-center gap-2 text-sm">
                <FieldCheckbox
                  checked={selectedTenants.includes(t.id)}
                  onChange={(e) =>
                    setSelectedTenants((prev) =>
                      e.target.checked ? [...prev, t.id] : prev.filter((x) => x !== t.id),
                    )
                  }
                />
                <span>
                  {t.name} ({t.id})
                </span>
              </Label>
            ))}
          </div>
          <div className="mt-4 flex flex-wrap gap-2">
            <Button
              type="button"
              disabled={busy || selectedTenants.length === 0}
              onClick={() =>
                act(async () => {
                  await bindPackageTenants(bindPkg.id, selectedTenants);
                  setBindPkg(null);
                }, '已批量添加套餐企业。')
              }
            >
              批量绑定选中企业
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={busy || selectedTenants.length === 0}
              onClick={() =>
                act(async () => {
                  await unbindPackageTenants(bindPkg.id, selectedTenants);
                  setBindPkg(null);
                }, '已批量移除套餐企业。')
              }
            >
              批量移除选中企业
            </Button>
          </div>
        </AdminDialog>
      )}

      {removing && (
        <ConfirmDialog
          title={`删除租户套餐「${removing.name}」？`}
          description="删除后将同时解绑该套餐下的企业关联。"
          busy={busy}
          error={error}
          onClose={() => setRemoving(null)}
          onConfirm={() =>
            act(async () => {
              await removeTenantPackage(removing.id);
              setRemoving(null);
            }, '租户套餐已删除。')
          }
        />
      )}
    </Panel>
  );
}
