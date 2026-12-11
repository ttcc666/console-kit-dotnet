// 渲染菜单节点的新建/编辑对话框，处理类型联动、页面操作创建和角色授权。
import { Save, X } from 'lucide-react';
import { type Dispatch, type FormEvent, type SetStateAction } from 'react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { ErrorAlert, FieldCheckbox, FieldOption, FieldSelect } from '@/components/console-fields';
import { AdminDialog } from '@/shared/admin';
import { menuIcons } from '@/shared/menu-icons';
import { menuNodeLabel, pageActionLabel, pageRouteLabel } from '@/shared/locale';
import type { TreeBranch } from '@/shared/tree';
import type { MenuRoleOption, MenuRouteOption, MenuTreeItem } from './api';
import { useWorkspace } from '@/shared/workspace-context';

const menuKindKeys: Record<string, string> = {
  directory: 'configuration.menu.kind.directory',
  menu: 'configuration.menu.kind.menu',
  button: 'configuration.menu.kind.action',
};

export type MenuDraft = {
  id: string;
  label: string;
  labels?: Record<string, string> | null;
  kind: string;
  parentId?: string | null;
  routeKey?: string | null;
  routePath?: string | null;
  enabled?: boolean;
  version?: number;
  roleIds?: string[] | null;
  newActions?: { key: string; roleIds?: string[] }[];
  permission?: string | null;
  visible?: boolean;
  order?: number;
  icon?: string | null;
};

/**
 * 编辑或新建菜单树节点（目录、页面、按钮操作）的表单对话框。
 */
export function MenuNodeFormDialog({
  editor,
  setEditor,
  rows,
  routes,
  permissions,
  roles,
  platform,
  protectedKey,
  pending,
  error,
  onSave,
  onClose,
}: {
  editor: MenuDraft;
  setEditor: Dispatch<SetStateAction<MenuDraft | null>>;
  rows: TreeBranch<MenuTreeItem>[];
  routes: MenuRouteOption[];
  permissions: string[];
  roles: MenuRoleOption[];
  platform: boolean;
  protectedKey: string;
  pending: boolean;
  error: string;
  onSave: (e: FormEvent) => void;
  onClose: () => void;
}) {
  const { t, locale } = useWorkspace();
  const menuKindLabel = (kind: string) => t(menuKindKeys[kind] ?? 'configuration.menu.kind.unknown');
  const isManagement = editor.kind === 'menu' && editor.routeKey === protectedKey;
  const parentKinds = editor.kind === 'button' ? ['menu'] : ['directory'];
  const parent = rows.find((row) => row.id === String(editor.parentId ?? ''));
  const routeKey = editor.kind === 'button' ? parent?.routeKey : editor.routeKey;
  const relevant = permissions.filter((value) => platform || value.startsWith((routeKey ?? '') + ':'));
  const actions = routes.find((r) => r.key === routeKey)?.actions ?? [];
  const grantable =
    editor.kind === 'button'
      ? actions.find((action) => action.key === editor.permission)?.grantable
      : routes.find((route) => route.key === routeKey)?.grantable;

  function set<K extends keyof MenuDraft>(key: K, value: MenuDraft[K]) {
    setEditor((x) => (x ? { ...x, [key]: value } : x));
  }

  return (
    <AdminDialog
      title={editor.id === 'new' ? t('configuration.menu.newNode') : t('configuration.menu.editNode')}
      wide
      busy={pending}
      onClose={onClose}
    >
      <form onSubmit={onSave}>
        {error && <ErrorAlert>{error}</ErrorAlert>}
        <div className="grid gap-4 md:grid-cols-2">
          <Label>
            {t('configuration.menu.type')}
            <FieldSelect
              value={editor.kind}
              disabled={editor.id !== 'new'}
              onChange={(e) =>
                setEditor(
                  (x) =>
                    x && {
                      ...x,
                      kind: e.target.value,
                      parentId: (
                        e.target.value === 'button'
                          ? parent?.kind === 'menu'
                          : parent?.kind === 'directory'
                      )
                        ? x.parentId
                        : '',
                      routeKey: '',
                      permission: '',
                    },
                )
              }
            >
              {Object.entries(menuKindKeys).map(([key]) => (
                <FieldOption key={key} value={key}>
                  {menuKindLabel(key)}
                </FieldOption>
              ))}
            </FieldSelect>
          </Label>
          <Label>
            {t('configuration.menu.name')}
            <Input
              required
              maxLength={60}
              value={editor.label}
              onChange={(e) => set('label', e.target.value)}
            />
          </Label>
          {locale.supportedLocales.map((item) => (
            <Label key={item.key}>
              {t('configuration.menu.localizedName', { locale: item.label })}
              <Input
                maxLength={60}
                placeholder={t('configuration.menu.localizedPlaceholder')}
                value={editor.labels?.[item.key] ?? ''}
                onChange={(e) =>
                  set('labels', {
                    ...(editor.labels ?? {}),
                    [item.key]: e.target.value,
                  })
                }
              />
            </Label>
          ))}
          <Label>
            {t('configuration.menu.parentNode')}
            <FieldSelect
              disabled={isManagement}
              required={editor.kind === 'button'}
              value={editor.parentId || ''}
              onChange={(e) =>
                setEditor(
                  (x) =>
                    x && {
                      ...x,
                      parentId: e.target.value,
                      permission: x.kind === 'button' ? '' : x.permission,
                    },
                )
              }
            >
              <FieldOption value="">
                {editor.kind === 'button'
                  ? t('configuration.menu.selectParentMenu')
                  : t('configuration.menu.topLevel')}
              </FieldOption>
              {rows
                .filter((row) => parentKinds.includes(row.kind) && row.id !== editor.id)
                .map((row) => (
                  <FieldOption key={row.id} value={row.id}>
                    {menuNodeLabel(row, locale.activeLocale, t)}
                  </FieldOption>
                ))}
            </FieldSelect>
          </Label>
          {editor.kind === 'menu' && (
            <Label>
              {t('configuration.menu.page')}
              <FieldSelect
                disabled={isManagement}
                required
                value={editor.routeKey || ''}
                onChange={(e) =>
                  setEditor(
                    (x) =>
                      x && {
                        ...x,
                        routeKey: e.target.value,
                        newActions: undefined,
                        routePath: x.routePath || e.target.value,
                        parentId: e.target.value === protectedKey ? '' : x.parentId,
                        permission: '',
                      },
                  )
                }
              >
                <FieldOption value="">{t('configuration.common.select')}</FieldOption>
                {routes.map((row) => (
                  <FieldOption key={row.key} value={row.key}>
                    {pageRouteLabel(row.key, t)}
                  </FieldOption>
                ))}
              </FieldSelect>
            </Label>
          )}
          {editor.kind === 'menu' && (
            <Label>
              {t('configuration.menu.routePath')}
              <Input
                required
                disabled={isManagement}
                value={editor.routePath || ''}
                placeholder="reports/monthly"
                onChange={(e) => set('routePath', e.target.value)}
              />
            </Label>
          )}
          {editor.kind !== 'directory' && (
            <Label>
              {t('configuration.menu.permission')}
              <FieldSelect
                disabled={isManagement}
                required={editor.kind === 'button'}
                value={editor.permission || ''}
                onChange={(e) => set('permission', e.target.value)}
              >
                <FieldOption value="">
                  {editor.kind === 'button'
                    ? t('configuration.common.select')
                    : t('configuration.menu.inheritPagePermission')}
                </FieldOption>
                {editor.kind === 'button' &&
                  actions.map((action) => (
                    <FieldOption value={action.key} key={action.key}>
                      {pageActionLabel(routeKey, action.key, t)}
                    </FieldOption>
                  ))}
                {relevant
                  .filter((value) => editor.kind !== 'button' || value === editor.permission)
                  .map((value) => (
                    <FieldOption value={value} key={value}>
                      {value}
                    </FieldOption>
                  ))}
              </FieldSelect>
            </Label>
          )}
          <Label>
            {t('configuration.menu.icon')}
            <FieldSelect value={editor.icon || ''} onChange={(e) => set('icon', e.target.value)}>
              <FieldOption value="">{t('configuration.menu.defaultIcon')}</FieldOption>
              {Object.keys(menuIcons).map((key) => (
                <FieldOption key={key} value={key}>
                  {t(`configuration.menu.icon.${key}`)}
                </FieldOption>
              ))}
            </FieldSelect>
          </Label>
          <Label>
            {t('configuration.common.sortOrder')}
            <Input
              type="number"
              min={0}
              max={10000}
              required
              value={editor.order ?? 100}
              onChange={(e) => set('order', Number(e.target.value))}
            />
          </Label>
        </div>
        {editor.kind === 'menu' && actions.length > 0 && (
          <fieldset className="my-3 space-y-2">
            <legend>{t('configuration.menu.pageActions')}</legend>
            {actions.map((action) => {
              const exists = rows.some((row) => row.parentId === editor.id && row.actionKey === action.key);
              const selected = editor.newActions?.find((item) => item.key === action.key);
              const remaining = (editor.newActions || []).filter((item) => item.key !== action.key);
              return (
                <div key={action.key}>
                  <Label className="check">
                    <FieldCheckbox
                      checked={exists || !!selected}
                      disabled={exists}
                      onChange={(e) =>
                        set('newActions', e.target.checked ? [...remaining, { key: action.key }] : remaining)
                      }
                    />
                    {pageActionLabel(routeKey, action.key, t)}
                  </Label>
                  {selected && action.grantable && roles.length > 0 && (
                    <div className="ms-6 flex flex-wrap gap-3">
                      {roles.map((role) => (
                        <Label className="check" key={role.key}>
                          <FieldCheckbox
                            checked={selected.roleIds?.includes(role.key) ?? false}
                            onChange={(e) =>
                              set('newActions', [
                                ...remaining,
                                {
                                  ...selected,
                                  roleIds: e.target.checked
                                    ? [...(selected.roleIds || []), role.key]
                                    : (selected.roleIds || []).filter((id) => id !== role.key),
                                },
                              ])
                            }
                          />
                          {role.label}
                        </Label>
                      ))}
                    </div>
                  )}
                </div>
              );
            })}
          </fieldset>
        )}
        {roles.length > 0 && editor.kind !== 'directory' && (Array.isArray(editor.roleIds) || grantable) && (
          <fieldset className="my-3 space-y-2">
            <legend>{t('configuration.menu.grantedRoles')}</legend>
            {roles.map((role) => (
              <Label className="check" key={role.key}>
                <FieldCheckbox
                  checked={editor.roleIds?.includes(role.key) ?? false}
                  onChange={(e) =>
                    set(
                      'roleIds',
                      e.target.checked
                        ? [...(editor.roleIds || []), role.key]
                        : (editor.roleIds || []).filter((id) => id !== role.key),
                    )
                  }
                />
                {role.label}
              </Label>
            ))}
          </fieldset>
        )}
        <Label className="check">
          <FieldCheckbox
            disabled={isManagement}
            checked={!!editor.visible}
            onChange={(e) => set('visible', e.target.checked)}
          />
          {t('configuration.common.visible')}
        </Label>
        <Label className="check">
          <FieldCheckbox
            disabled={isManagement}
            checked={!!editor.enabled}
            onChange={(e) => set('enabled', e.target.checked)}
          />
          {t('configuration.common.enabled')}
        </Label>
        <div className="actions">
          <Button disabled={pending}>
            <Save data-icon="inline-start" aria-hidden="true" />
            {t('configuration.common.save')}
          </Button>
          <Button type="button" variant="outline" disabled={pending} onClick={onClose}>
            <X data-icon="inline-start" aria-hidden="true" />
            {t('configuration.common.cancel')}
          </Button>
        </div>
      </form>
    </AdminDialog>
  );
}
