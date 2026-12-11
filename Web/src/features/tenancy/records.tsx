// 为成员、角色和部门配置列表及编辑表单。
import { ArrowLeftRight, Link2, List, ListTree, Mail, ShieldCheck, UserPlus } from 'lucide-react';
import { type ComponentType, useState } from 'react';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { ErrorAlert, FieldCheckbox, FieldSelect, FieldOption } from '@/components/console-fields';
import { AdminDialog, asArray } from '@/shared/admin';
import { useSchemaForm } from '@/shared/forms/useSchemaForm';
import { asError } from '@/shared/api/client';
import { menuNodeLabel } from '@/shared/locale';
import { type Translator, useTenantWorkspace, useWorkspace } from '@/shared/workspace-context';
import { RecordsPage, type RecordFieldsProps } from '@/shared/records/RecordsPage';
import { recordFields } from '@/shared/records/fields';
import { splitIds, readGrants, readData, type RecordOptions, type RecordRow } from '@/shared/records/api';
import { issueInvitation, createInviteSchema, type InviteForm } from './api';
import { Invitations } from './invitations';
import { PermissionPreview, OwnershipPanel } from './access';
import { OrganizationTree, scopeKeys, scopeKeySet } from './OrganizationTree';

type OptionChoice = { id: string; name: string };
type MenuNodeChoice = NonNullable<RecordOptions['menuNodes']>[number];

function names(
  options: RecordOptions,
  key: 'departments' | 'roles' | 'positions' | 'menuNodes',
  ids: unknown,
) {
  const list = asArray<OptionChoice>(options[key]);
  const labels = new Map(list.map((x) => [x.id, x.name]));
  const normalized = typeof ids === 'string' && ids ? [ids] : splitIds(ids);
  return normalized
    .map((id) => labels.get(id))
    .filter((v): v is string => Boolean(v))
    .join('、');
}

function positionNames(row: RecordRow) {
  return asArray<OptionChoice>(row.positions).map((x) => x.name);
}

function MemberFields({ editor, setEditor, options }: RecordFieldsProps) {
  const { t } = useWorkspace();
  const { check, select, multi } = recordFields(editor, setEditor, t);
  return (
    <>
      <p>{String(editor.name ?? '')}</p>
      {check('active', t('tenancy.status.enabled'))}
      {select('department', t('tenancy.members.department'), options.departments || [])}
      {multi('positionIds', t('tenancy.members.positions'), options.positions || [])}
      {multi('roleIds', t('tenancy.field.role'), options.roles || [])}
    </>
  );
}

const memberStatus = (row: RecordRow, t: Translator) =>
  row.owner
    ? t('tenancy.role.owner')
    : row.active
      ? t('tenancy.status.enabled')
      : t('tenancy.status.disabled');

const memberRecord = (t: Translator) => ({
  key: 'members',
  title: t('tenancy.records.members.title'),
  allowCreate: false,
  Fields: MemberFields as ComponentType<RecordFieldsProps>,
  prepare: (row: RecordRow | null) => ({
    name: row?.name ?? '',
    active: Boolean(row?.active),
    department: typeof row?.department === 'string' ? row.department : '',
    roleIds: asArray<OptionChoice>(row?.roles).map((x) => x.id),
    positionIds: asArray<OptionChoice>(row?.positions).map((x) => x.id),
  }),
  columns: [
    {
      label: t('tenancy.members.account_status'),
      cell: (r: RecordRow) => <Badge variant="outline">{memberStatus(r, t)}</Badge>,
    },
    { label: t('tenancy.field.department'), cell: (r: RecordRow) => String(r.departmentName ?? '—') },
    { label: t('tenancy.members.positions'), cell: (r: RecordRow) => positionNames(r).join('、') },
    {
      label: t('tenancy.field.role'),
      cell: (r: RecordRow) =>
        asArray<OptionChoice>(r.roles)
          .map((role) => role.name)
          .join('、'),
    },
  ],
  details: (r: RecordRow) => [
    [t('tenancy.members.account_status'), memberStatus(r, t)],
    [t('tenancy.field.department'), String(r.departmentName ?? '—')],
    [t('tenancy.members.positions'), positionNames(r).join('、')],
    [
      t('tenancy.field.role'),
      asArray<OptionChoice>(r.roles)
        .map((x) => x.name)
        .join('、'),
    ],
  ],
});

function InviteDialog({
  base,
  refresh,
  onClose,
}: {
  base: string;
  refresh: () => void;
  onClose: () => void;
}) {
  const { t } = useWorkspace();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [url, setUrl] = useState('');
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useSchemaForm(createInviteSchema(t), { email: '' });

  async function submit(data: InviteForm) {
    setBusy(true);
    setError('');
    try {
      const result = await issueInvitation(base, data);
      setUrl(location.origin + result.path);
      refresh();
    } catch (e: unknown) {
      setError(asError(e).message);
    } finally {
      setBusy(false);
    }
  }

  return (
    <AdminDialog
      title={t('tenancy.members.generate_invite')}
      description={t('tenancy.members.invite_warning')}
      busy={busy}
      onClose={onClose}
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      <form noValidate onSubmit={handleSubmit(submit)}>
        <Label>
          {t('tenancy.field.member_email')}
          <Input {...register('email')} type="email" aria-invalid={!!errors.email} />
        </Label>
        {errors.email?.message && <ErrorAlert>{errors.email.message}</ErrorAlert>}
        <Button disabled={busy}>
          <Link2 data-icon="inline-start" aria-hidden="true" />
          {t('tenancy.action.generate')}
        </Button>
      </form>
      {url && (
        <Label>
          {t('tenancy.members.invite_link_expiration')}
          <Input readOnly value={url} onFocus={(e) => e.target.select()} />
        </Label>
      )}
    </AdminDialog>
  );
}

/**
 * 管理租户成员及其权限、邀请和所有权相关对话框。
 */
export function MembersPage() {
  const { base, heading, editable, nav, security, refreshSecurity, t, refreshNavigation } =
    useTenantWorkspace();
  const [dialog, setDialog] = useState<
    ({ kind: 'invite' | 'owner' | 'invitations' } | { kind: 'preview'; member: RecordRow }) | null
  >(null);
  const close = () => setDialog(null);

  return (
    <RecordsPage
      {...{ base, heading, editable, t }}
      record={memberRecord(t)}
      hasEditOptions
      onSaved={refreshNavigation}
      toolbar={({ refresh, revision }) => (
        <>
          {(editable || nav.owner) && (
            <div className="actions">
              {editable && (
                <Button type="button" onClick={() => setDialog({ kind: 'invite' })}>
                  <UserPlus data-icon="inline-start" aria-hidden="true" />
                  {t('tenancy.members.invite')}
                </Button>
              )}
              {nav.owner && (
                <>
                  <Button variant="outline" onClick={() => setDialog({ kind: 'owner' })}>
                    <ArrowLeftRight data-icon="inline-start" aria-hidden="true" />
                    {t('tenancy.members.transfer_owner')}
                  </Button>
                  <Button variant="outline" onClick={() => setDialog({ kind: 'invitations' })}>
                    <Mail data-icon="inline-start" aria-hidden="true" />
                    {t('tenancy.members.manage_invitations')}
                  </Button>
                </>
              )}
            </div>
          )}
          {dialog?.kind === 'invite' && <InviteDialog {...{ base, refresh }} onClose={close} />}
          {dialog?.kind === 'invitations' && (
            <Invitations base={base} refreshKey={revision} onClose={close} />
          )}
          {dialog?.kind === 'owner' && (
            <OwnershipPanel base={base} status={security} refresh={refreshSecurity} onClose={close} />
          )}
          {dialog?.kind === 'preview' && (
            <PermissionPreview base={base} member={dialog.member} onClose={close} />
          )}
        </>
      )}
      rowActions={(row) =>
        nav.owner && (
          <DropdownMenuItem onSelect={() => setDialog({ kind: 'preview', member: row })}>
            <ShieldCheck aria-hidden="true" />
            {t('tenancy.access.view_effective_permissions')}
          </DropdownMenuItem>
        )
      }
    />
  );
}

function RoleFields({ editor, setEditor, options }: RecordFieldsProps) {
  const { locale, t } = useWorkspace();
  const { name, multi, set } = recordFields(editor, setEditor, t);
  const nodes = options.menuNodes ?? [];
  const nodeIds = splitIds(editor.nodeIds);
  const grants = readGrants(editor.grants);
  const dataScope = typeof editor.dataScope === 'string' ? editor.dataScope : 'own';

  const toggle = (node: MenuNodeChoice, checked: boolean) => {
    const selected = new Set<string>(nodeIds);
    if (checked) {
      selected.add(node.id);
      if (node.kind === 'button' && node.parentId) selected.add(node.parentId);
    } else {
      selected.delete(node.id);
      for (const child of nodes.filter((item) => item.parentId === node.id)) selected.delete(child.id);
    }
    set('nodeIds', [...selected]);
  };

  const choiceLabel = (node: MenuNodeChoice) => {
    const label = menuNodeLabel(
      { label: node.name, labelKey: node.labelKey, labels: node.labels },
      locale.activeLocale,
      t,
    );
    if (node.kind !== 'button' || !node.menuName) return label;
    const actionLabel = node.name.startsWith(node.menuName + ' / ')
      ? node.name.slice(node.menuName.length + 3)
      : node.name;
    const translatedMenu = menuNodeLabel(
      { label: node.menuName, labelKey: node.menuLabelKey, labels: node.menuLabels },
      locale.activeLocale,
      t,
    );
    const translatedAction = menuNodeLabel(
      { label: actionLabel, labelKey: node.labelKey, labels: node.labels },
      locale.activeLocale,
      t,
    );
    return `${translatedMenu} / ${translatedAction}`;
  };

  const choice = (node: MenuNodeChoice) => (
    <Label key={node.id} className="check">
      <FieldCheckbox
        checked={nodeIds.includes(node.id)}
        onChange={(event) => toggle(node, event.target.checked)}
      />
      {choiceLabel(node)}
      {!node.enabled && t('tenancy.status.disabled_parenthesized')}
    </Label>
  );

  return (
    <>
      {name()}
      <fieldset>
        <legend>{t('tenancy.role_fields.menus_buttons')}</legend>
        {nodeIds
          .filter((id) => !nodes.some((node) => node.id === id))
          .map((id) => (
            <Label key={id} className="check">
              <FieldCheckbox
                checked
                onCheckedChange={() =>
                  set(
                    'nodeIds',
                    nodeIds.filter((item) => item !== id),
                  )
                }
              />
              {t('tenancy.role_fields.invalid_grant', { id: id })}
            </Label>
          ))}
        {nodes
          .filter((node) => node.kind === 'menu')
          .map((node) => (
            <div key={node.id} className="py-1">
              {choice(node)}
              <div className="ps-5">{nodes.filter((item) => item.parentId === node.id).map(choice)}</div>
            </div>
          ))}
      </fieldset>
      {grants.length > 0 &&
        multi(
          'retainedGrants',
          t('tenancy.role_fields.retained_grants'),
          grants.map((key) => ({ id: key, name: key })),
        )}
      <Label>
        {t('tenancy.role_fields.directory_scope')}
        <FieldSelect
          value={dataScope}
          onChange={(e) =>
            setEditor(
              (x) =>
                x && {
                  ...x,
                  dataScope: e.target.value,
                  dataDepartmentIds: e.target.value === 'custom' ? x.dataDepartmentIds : [],
                },
            )
          }
        >
          {scopeKeys
            .filter((key) => key !== 'union')
            .map((key) => (
              <FieldOption key={key} value={key}>
                {t(`tenancy.scope.${key}`)}
              </FieldOption>
            ))}
        </FieldSelect>
      </Label>
      {dataScope === 'custom' &&
        multi('dataDepartmentIds', t('tenancy.role_fields.visible_departments'), options.departments || [])}
    </>
  );
}

const roleRecord = (t: Translator) => ({
  key: 'roles',
  title: t('tenancy.records.roles.title'),
  Fields: RoleFields as ComponentType<RecordFieldsProps>,
  prepare: (r: RecordRow | null) => ({
    name: r?.name ?? '',
    grants: readGrants(r?.grants),
    retainedGrants: readGrants(r?.grants),
    nodeIds: splitIds(r?.nodeIds),
    dataScope: typeof r?.dataScope === 'string' && r.dataScope ? r.dataScope : 'own',
    dataDepartmentIds: splitIds(r?.dataDepartmentIds),
  }),
  columns: [
    {
      label: t('tenancy.role_fields.directory_scope'),
      cell: (r: RecordRow) =>
        scopeKeySet.has(String(r.dataScope ?? ''))
          ? t(`tenancy.scope.${String(r.dataScope ?? '')}`)
          : String(r.dataScope ?? '') || '—',
    },
    {
      label: t('tenancy.role_fields.visible_departments'),
      cell: (r: RecordRow, o: RecordOptions) => names(o, 'departments', r.dataDepartmentIds),
    },
  ],
  details: (r: RecordRow, o: RecordOptions) => [
    [
      t('tenancy.role_fields.directory_scope'),
      scopeKeySet.has(String(r.dataScope ?? ''))
        ? t(`tenancy.scope.${String(r.dataScope ?? '')}`)
        : String(r.dataScope ?? '') || '—',
    ],
    [t('tenancy.role_fields.visible_departments'), names(o, 'departments', r.dataDepartmentIds)],
    [t('tenancy.role_fields.menus_buttons'), names(o, 'menuNodes', r.nodeIds)],
    [t('tenancy.role_fields.retained_grants'), readGrants(r.grants).join('、')],
  ],
});

/**
 * 根据租户可授予权限编辑角色，保存后刷新导航。
 */
export function RolesPage() {
  const { base, heading, editable, nav, t, refreshNavigation } = useTenantWorkspace();
  return (
    <RecordsPage
      {...{ base, heading, editable, t }}
      record={roleRecord(t)}
      onSaved={refreshNavigation}
      grants={nav.grants}
    />
  );
}

function DepartmentFields({ editor, setEditor, options }: RecordFieldsProps) {
  const { t } = useWorkspace();
  const { name, select } = recordFields(editor, setEditor, t);
  return (
    <>
      {name()}
      {select(
        'parent',
        t('tenancy.departments.parent'),
        (options.departments || []).filter((x) => x.id !== editor.id),
      )}
    </>
  );
}

const departmentRecord = (t: Translator) => ({
  key: 'departments',
  title: t('tenancy.records.departments.title'),
  Fields: DepartmentFields as ComponentType<RecordFieldsProps>,
  prepare: (r: RecordRow | null) => ({
    name: r?.name ?? '',
    parent: typeof readData(r).parent === 'string' ? readData(r).parent : '',
  }),
  columns: [
    {
      label: t('tenancy.departments.parent'),
      cell: (r: RecordRow, o: RecordOptions) =>
        names(o, 'departments', readData(r).parent) || t('tenancy.departments.top_level'),
    },
  ],
  details: (r: RecordRow, o: RecordOptions) => [
    [t('tenancy.departments.parent'), names(o, 'departments', readData(r).parent) || '—'],
  ],
});

/**
 * 在组织树和部门列表之间切换，新增和编辑共用弹窗编辑器。
 */
export function DepartmentsPage() {
  const { base, heading, editable, t } = useTenantWorkspace();
  const [view, setView] = useState<'tree' | 'list'>('tree');
  return (
    <RecordsPage
      {...{ base, heading, editable, t }}
      record={departmentRecord(t)}
      showList={view === 'list'}
      above={({ edit, revision }) => (
        <>
          <div
            className="mb-6 flex flex-wrap gap-2"
            role="group"
            aria-label={t('tenancy.departments.view_mode')}
          >
            <Button
              type="button"
              variant={view === 'tree' ? 'default' : 'outline'}
              aria-pressed={view === 'tree'}
              onClick={() => setView('tree')}
            >
              <ListTree data-icon="inline-start" aria-hidden="true" />
              {t('tenancy.departments.tree_view')}
            </Button>
            <Button
              type="button"
              variant={view === 'list' ? 'default' : 'outline'}
              aria-pressed={view === 'list'}
              onClick={() => setView('list')}
            >
              <List data-icon="inline-start" aria-hidden="true" />
              {t('tenancy.departments.list_view')}
            </Button>
          </div>
          {view === 'tree' && <OrganizationTree {...{ base, edit, revision }} />}
        </>
      )}
    />
  );
}
