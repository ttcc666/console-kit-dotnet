// 管理平台导航、租户默认菜单模板和租户菜单树的展示、展开折叠与增删改交互。
import { type FormEvent, useState } from 'react';
import { ChevronRight, FolderTree, ListTree, Pencil, Plus, Trash2 } from 'lucide-react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { ErrorAlert } from '@/components/console-fields';
import { AdminDialog, ConfirmBar, Details, Panel, RecordsTable, RowActions } from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { menuIcons } from '@/shared/menu-icons';
import { menuNodeLabel, pageRouteLabel } from '@/shared/locale';
import { usePageActions } from '@/shared/page-actions';
import { useWorkspace } from '@/shared/workspace-context';
import { normalizeTree, type TreeBranch } from '@/shared/tree';
import { fetchMenuTree, type MenuTreeItem, removeMenuTreeNode, saveMenuTreeNode } from './api';
import { type MenuDraft, MenuNodeFormDialog } from './MenuNodeFormDialog';

type MenuNodeEntry = TreeBranch<MenuTreeItem>;

const NEW_MENU_NODE: MenuDraft = {
  id: 'new',
  label: '',
  labels: {},
  kind: 'directory',
  parentId: '',
  routeKey: '',
  routePath: '',
  enabled: true,
  permission: '',
  visible: true,
  order: 100,
};

/**
 * 加载菜单树并管理新增、编辑、详情与删除节点的交互。
 */
export function ManageMenuTree({
  base,
  editable,
  changed,
  template = false,
}: {
  base: string;
  editable: boolean;
  changed?: () => void;
  template?: boolean;
}) {
  const { t, locale } = useWorkspace();
  const [editor, setEditor] = useState<MenuDraft | null>(null);
  const [remove, setRemove] = useState<MenuNodeEntry | null>(null);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState('');
  const [detail, setDetail] = useState<MenuNodeEntry | null>(null);
  const [collapsed, setCollapsed] = useState(new Set<string>());

  const platform = base === '/api/platform' && !template;
  const can = usePageActions();
  const canSave = editable && can('save');
  const canDelete = editable && can('delete');
  const protectedKey = platform ? 'platform-menus' : 'menus';

  const treeUrl = template
    ? operationPath('getTenantMenuTemplate')
    : base === '/api/platform'
      ? operationPath('getPlatformMenuTree') + '?manage=true'
      : operationPath('getMenuTree', { tenant: tenantFromBase(base) }) + '?manage=true';
  const resource = useGeneratedResource(treeUrl, (signal) => fetchMenuTree(base, template, signal));

  const { roots, rows } = normalizeTree<MenuTreeItem>(resource.data?.items);
  const routes = resource.data?.routes ?? [];
  const permissions = resource.data?.permissions ?? [];
  const roles = resource.data?.roles ?? [];

  function start(data: Partial<MenuDraft>) {
    setEditor({ ...NEW_MENU_NODE, ...data, labels: { ...(data.labels ?? {}) } });
    setRemove(null);
    setError('');
  }

  async function commit(fn: () => Promise<unknown>) {
    setError('');
    setPending(true);
    try {
      await fn();
      setEditor(null);
      setRemove(null);
      resource.reload();
      changed?.();
    } catch (err: unknown) {
      setError(asError(err).message);
    } finally {
      setPending(false);
    }
  }

  function save(e: FormEvent) {
    e.preventDefault();
    if (!editor) return;
    void commit(() =>
      saveMenuTreeNode(base, template, editor.id, {
        kind: editor.kind,
        label: editor.label,
        labels: editor.labels,
        icon: editor.icon || null,
        order: Number(editor.order) || 0,
        visible: !!editor.visible,
        enabled: !!editor.enabled,
        expectedVersion: editor.version ?? null,
        routePath: editor.kind === 'menu' ? editor.routePath : null,
        componentKey: editor.kind === 'menu' ? editor.routeKey : null,
        roleIds: editor.roleIds,
        newActions: editor.newActions,
        parentId: editor.parentId || null,
        routeKey: editor.kind === 'menu' ? editor.routeKey : null,
        permission: editor.kind === 'directory' ? null : editor.permission || null,
      }),
    );
  }

  const actionsFor = (key: string | null | undefined) => routes.find((r) => r.key === key)?.actions ?? [];

  function visibleRows(
    nodes: MenuNodeEntry[],
    depth: number,
  ): { id: string; node: MenuNodeEntry; depth: number }[] {
    return nodes.flatMap((node) => [
      { id: node.id, node, depth },
      ...(collapsed.has(node.id) ? [] : visibleRows(node.children, depth + 1)),
    ]);
  }

  function renderRow({ node, depth }: { node: MenuNodeEntry; depth: number }) {
    const Icon =
      (node.icon ? menuIcons[node.icon] : undefined) || (node.kind === 'directory' ? FolderTree : ListTree);
    const open = !collapsed.has(node.id);
    const path =
      node.kind !== 'menu'
        ? '—'
        : platform
          ? node.routeKey === 'tenant-picker'
            ? '/'
            : '/platform/' + (node.routePath ?? '')
          : '/workspace/' + (template ? '{tenant}' : tenantFromBase(base)) + '/' + (node.routePath ?? '');

    const displayLabel = menuNodeLabel(node, locale.activeLocale, t);
    return [
      <div className="flex items-center gap-2" style={{ paddingInlineStart: depth * 16 }}>
        {node.children.length > 0 ? (
          <Button
            size="icon"
            variant="ghost"
            className="size-6"
            aria-expanded={open}
            aria-label={
              (open ? t('configuration.menu.collapse') : t('configuration.menu.expand')) + ` ${displayLabel}`
            }
            onClick={() =>
              setCollapsed((previous) => {
                const next = new Set(previous);
                if (open) next.add(node.id);
                else next.delete(node.id);
                return next;
              })
            }
          >
            <ChevronRight className={open ? 'rotate-90' : ''} />
          </Button>
        ) : (
          <span className="w-6" />
        )}
        <Icon className="size-4" />
        <Button size="sm" variant="ghost" onClick={() => setDetail(node)}>
          {displayLabel}
        </Button>
        {!node.visible && <Badge variant="outline">{t('configuration.common.hidden')}</Badge>}
        {!node.enabled && <Badge variant="outline">{t('configuration.common.disabled')}</Badge>}
      </div>,
      <code>{path}</code>,
      node.kind === 'menu' ? node.routeKey : '—',
      node.permission || '—',
      node.order,
      <Badge variant="secondary">{t(`configuration.menu.kind.${node.kind}`)}</Badge>,
      (canSave || canDelete) && (
        <RowActions name={displayLabel}>
          {canSave &&
            (node.kind === 'directory' || (node.kind === 'menu' && actionsFor(node.routeKey).length > 0)) && (
              <DropdownMenuItem
                onSelect={() =>
                  start({
                    ...NEW_MENU_NODE,
                    parentId: node.id,
                    kind: node.kind === 'directory' ? 'menu' : 'button',
                  })
                }
              >
                <Plus aria-hidden="true" />
                {t('configuration.menu.addChild')}
              </DropdownMenuItem>
            )}
          {canSave && (
            <DropdownMenuItem onSelect={() => start(node)}>
              <Pencil aria-hidden="true" />
              {t('configuration.common.edit')}
            </DropdownMenuItem>
          )}
          {canDelete && !(node.kind === 'menu' && node.routeKey === protectedKey) && (
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setRemove(node);
              }}
            >
              <Trash2 aria-hidden="true" />
              {t('configuration.common.delete')}
            </DropdownMenuItem>
          )}
        </RowActions>
      ),
    ];
  }

  return (
    <Panel
      title={
        template
          ? t('configuration.menu.tenantDefault')
          : platform
            ? t('configuration.menu.platformTitle')
            : t('configuration.menu.tenantTitle')
      }
      description={
        template
          ? t('configuration.menu.templateDescription')
          : platform
            ? t('configuration.menu.platformDescription')
            : t('configuration.menu.tenantDescription')
      }
      action={
        canSave && (
          <Button type="button" size="sm" onClick={() => start(NEW_MENU_NODE)}>
            <Plus data-icon="inline-start" aria-hidden="true" />
            {t('configuration.menu.newNode')}
          </Button>
        )
      }
    >
      {error && !editor && <ErrorAlert>{error}</ErrorAlert>}
      {detail && (
        <AdminDialog title={t('configuration.menu.viewNode')} onClose={() => setDetail(null)}>
          <Details
            items={[
              [t('configuration.menu.name'), menuNodeLabel(detail, locale.activeLocale, t)],
              [t('configuration.menu.type'), t(`configuration.menu.kind.${detail.kind}`)],
              [
                t('configuration.menu.parentNode'),
                (() => {
                  const parentRow = rows.find((row) => row.id === String(detail.parentId ?? ''));
                  return parentRow ? menuNodeLabel(parentRow, locale.activeLocale, t) : undefined;
                })(),
              ],
              [
                t('configuration.menu.page'),
                (() => {
                  const route = routes.find((row) => row.key === detail.routeKey);
                  return route ? pageRouteLabel(route.key, t) : undefined;
                })(),
              ],
              [t('configuration.menu.permission'), detail.permission],
              [t('configuration.common.sortOrder'), detail.order],
              [
                t('configuration.menu.visibility'),
                detail.visible ? t('configuration.common.visible') : t('configuration.common.hidden'),
              ],
            ]}
          />
        </AdminDialog>
      )}
      {editor && (
        <MenuNodeFormDialog
          editor={editor}
          setEditor={setEditor}
          rows={rows}
          routes={routes}
          permissions={permissions}
          roles={roles}
          platform={platform}
          protectedKey={protectedKey}
          pending={pending}
          error={error}
          onSave={save}
          onClose={() => setEditor(null)}
        />
      )}
      {remove && (
        <ConfirmBar
          title={`${t('configuration.menu.deleteNode')} “${menuNodeLabel(remove, locale.activeLocale, t)}”?`}
          confirm={() => void commit(() => removeMenuTreeNode(base, template, remove.id, remove.version))}
          close={() => setRemove(null)}
          busy={pending}
        />
      )}
      <RecordsTable
        emptyText={t('configuration.menu.noNodes')}
        resource={resource}
        name={platform ? t('configuration.menu.platformTitle') : t('configuration.menu.tenantTitle')}
        headers={[
          t('configuration.menu.menuName'),
          t('configuration.menu.routePath'),
          t('configuration.menu.boundPage'),
          t('configuration.menu.permissionKey'),
          t('configuration.common.sortOrder'),
          t('configuration.menu.type'),
          t('configuration.common.actions'),
        ]}
        rows={visibleRows(roots, 0)}
        render={renderRow}
      />
    </Panel>
  );
}
