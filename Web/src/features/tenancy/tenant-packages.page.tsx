import { Building2, CheckCheck, Link2, Pencil, Plus, Save, Trash2, Unlink, X } from 'lucide-react';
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
import { menuNodeLabel } from '@/shared/locale';
import { useWorkspace } from '@/shared/workspace-context';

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
  const { locale, t } = useWorkspace();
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
      setError(e instanceof Error ? e.message : t('tenancy.error.operation_failed'));
    } finally {
      setBusy(false);
    }
  }

  function flattenMenu(
    nodes: MenuTreeNode[],
    depth = 0,
  ): {
    id: string;
    label: string;
    labelKey: string | null;
    labels: Record<string, string> | null;
    kind: string;
    depth: number;
  }[] {
    return nodes.flatMap((n) => [
      {
        id: n.id,
        label: String(n.label ?? ''),
        labelKey: typeof n.labelKey === 'string' ? n.labelKey : null,
        labels: (n.labels as Record<string, string> | null | undefined) ?? null,
        kind: String(n.kind ?? 'menu'),
        depth,
      },
      ...flattenMenu(n.children, depth + 1),
    ]);
  }
  const menuTreeNodes = flattenMenu(normalizeTree(menuTemplateRes.data?.items).roots);

  return (
    <Panel
      title={t('tenancy.packages.title')}
      description={t('tenancy.packages.description')}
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
          <Plus data-icon="inline-start" aria-hidden="true" />
          {t('tenancy.packages.create')}
        </Button>
      }
    >
      {error && !editor && !bindPkg && !removing && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}

      <RecordsTable
        toolbar={<PageSearch search={search} label={t('tenancy.packages.search')} />}
        resource={resource}
        name={t('tenancy.packages.title')}
        emptyText={t('tenancy.packages.empty')}
        headers={[
          t('tenancy.field.name'),
          t('tenancy.packages.code'),
          t('tenancy.lifecycle.member_limit_short'),
          t('tenancy.packages.menu_count'),
          t('tenancy.packages.tenant_count'),
          t('tenancy.field.status'),
          t('tenancy.field.actions'),
        ]}
        rows={resource.data?.items ?? []}
        render={(row) => [
          row.name,
          row.code,
          row.maxMembers ?? t('tenancy.value.unlimited'),
          row.menuNodeIds.length,
          row.tenantIds.length,
          <Badge variant="outline">
            {row.enabled ? t('tenancy.status.enabled') : t('tenancy.status.disabled')}
          </Badge>,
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
              <Pencil aria-hidden="true" />
              {t('tenancy.packages.edit_menu_permissions')}
            </DropdownMenuItem>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setBindPkg(row);
                setSelectedTenants(row.tenantIds);
              }}
            >
              <Building2 aria-hidden="true" />
              {t('tenancy.packages.manage_tenants')}
            </DropdownMenuItem>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setRemoving(row);
              }}
            >
              <Trash2 aria-hidden="true" />
              {t('tenancy.packages.delete')}
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />}

      {editor && (
        <AdminDialog
          title={editor.isNew ? t('tenancy.packages.create_title') : t('tenancy.packages.edit_title')}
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
                editor.isNew ? t('tenancy.packages.created') : t('tenancy.packages.updated'),
              );
            }}
          >
            <div className="grid gap-3 sm:grid-cols-2">
              <Label>
                {t('tenancy.packages.code')}
                <Input
                  required
                  maxLength={40}
                  value={editor.code}
                  onChange={(e) => setEditor({ ...editor, code: e.target.value })}
                />
              </Label>
              <Label>
                {t('tenancy.field.tenant_name')}
                <Input
                  required
                  maxLength={100}
                  value={editor.name}
                  onChange={(e) => setEditor({ ...editor, name: e.target.value })}
                />
              </Label>
              <Label>
                {t('tenancy.lifecycle.member_limit')}
                <Input
                  type="number"
                  min={1}
                  max={100000}
                  value={editor.maxMembers}
                  onChange={(e) => setEditor({ ...editor, maxMembers: e.target.value })}
                />
              </Label>
              <Label>
                {t('tenancy.field.description')}
                <Input
                  maxLength={240}
                  value={editor.description ?? ''}
                  onChange={(e) => setEditor({ ...editor, description: e.target.value })}
                />
              </Label>
            </div>
            <div>
              <div className="mb-1 flex items-center justify-between text-sm font-medium">
                <span>
                  {t('tenancy.packages.menu_permissions_count', { count: String(editor.menuNodeIds.length) })}
                </span>
                <div className="flex gap-1">
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => setEditor({ ...editor, menuNodeIds: menuTreeNodes.map((n) => n.id) })}
                  >
                    <CheckCheck data-icon="inline-start" aria-hidden="true" />
                    {t('tenancy.action.select_all')}
                  </Button>
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => setEditor({ ...editor, menuNodeIds: [] })}
                  >
                    <X data-icon="inline-start" aria-hidden="true" />
                    {t('tenancy.action.clear')}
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
                    <span>{menuNodeLabel(node, locale.activeLocale, t)}</span>
                    <Badge variant="outline" className="text-[10px]">
                      {node.kind === 'directory'
                        ? t('tenancy.field.directory')
                        : node.kind === 'button'
                          ? t('tenancy.field.button')
                          : t('tenancy.field.menu')}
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
                  {t('tenancy.status.enabled')}
                </Label>
                {!editor.isNew && editor.tenantIds.length > 0 && (
                  <Label className="check relative">
                    <FieldCheckbox
                      checked={editor.syncBoundMaxMembers}
                      onChange={(e) => setEditor({ ...editor, syncBoundMaxMembers: e.target.checked })}
                    />
                    {t('tenancy.packages.sync_bound_limit', { count: String(editor.tenantIds.length) })}
                  </Label>
                )}
              </div>
              <Button type="submit" disabled={busy}>
                <Save data-icon="inline-start" aria-hidden="true" />
                {t('tenancy.action.save')}
              </Button>
            </div>
          </form>
        </AdminDialog>
      )}

      {bindPkg && (
        <AdminDialog
          title={t('tenancy.packages.manage_tenants_title', { name: bindPkg.name })}
          busy={busy}
          onClose={() => setBindPkg(null)}
        >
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
                }, t('tenancy.packages.tenants_added'))
              }
            >
              <Link2 data-icon="inline-start" aria-hidden="true" />
              {t('tenancy.packages.bind_selected')}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={busy || selectedTenants.length === 0}
              onClick={() =>
                act(async () => {
                  await unbindPackageTenants(bindPkg.id, selectedTenants);
                  setBindPkg(null);
                }, t('tenancy.packages.tenants_removed'))
              }
            >
              <Unlink data-icon="inline-start" aria-hidden="true" />
              {t('tenancy.packages.unbind_selected')}
            </Button>
          </div>
        </AdminDialog>
      )}

      {removing && (
        <ConfirmDialog
          title={t('tenancy.packages.delete_title', { name: removing.name })}
          description={t('tenancy.packages.delete_description')}
          busy={busy}
          error={error}
          onClose={() => setRemoving(null)}
          onConfirm={() =>
            act(async () => {
              await removeTenantPackage(removing.id);
              setRemoving(null);
            }, t('tenancy.packages.deleted'))
          }
        />
      )}
    </Panel>
  );
}
