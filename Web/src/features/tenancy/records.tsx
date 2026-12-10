// 为成员、角色和部门配置列表及编辑表单。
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
import { useTenantWorkspace } from '@/shared/workspace-context';
import { RecordsPage, type RecordFieldsProps } from '@/shared/records/RecordsPage';
import { recordFields } from '@/shared/records/fields';
import {
  splitIds,
  readGrants,
  readData,
  onOff,
  type RecordOptions,
  type RecordRow,
} from '@/shared/records/api';
import { issueInvitation, inviteSchema, type InviteForm } from './api';
import { Invitations } from './invitations';
import { PermissionPreview, OwnershipPanel } from './access';
import { OrganizationTree, scopeLabels } from './OrganizationTree';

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
  const { check, select, multi } = recordFields(editor, setEditor);
  return (
    <>
      <p>{String(editor.name ?? '')}</p>
      {check('active', '已启用')}
      {select('department', '所属组织', options.departments || [])}
      {multi('positionIds', '所属岗位', options.positions || [])}
      {multi('roleIds', '角色', options.roles || [])}
    </>
  );
}

const memberStatus = (row: RecordRow) => (row.owner ? '所有者' : onOff(row.active));

const members = {
  key: 'members',
  title: '成员',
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
    { label: '账号状态', cell: (r: RecordRow) => <Badge variant="outline">{memberStatus(r)}</Badge> },
    { label: '部门', cell: (r: RecordRow) => String(r.departmentName ?? '—') },
    { label: '岗位', cell: (r: RecordRow) => positionNames(r).join('、') },
    {
      label: '角色',
      cell: (r: RecordRow) =>
        asArray<OptionChoice>(r.roles)
          .map((role) => role.name)
          .join('、'),
    },
  ],
  details: (r: RecordRow) => [
    ['账号状态', memberStatus(r)],
    ['部门', String(r.departmentName ?? '—')],
    ['岗位', positionNames(r).join('、')],
    [
      '角色',
      asArray<OptionChoice>(r.roles)
        .map((x) => x.name)
        .join('、'),
    ],
  ],
};

function InviteDialog({
  base,
  refresh,
  onClose,
}: {
  base: string;
  refresh: () => void;
  onClose: () => void;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [url, setUrl] = useState('');
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useSchemaForm(inviteSchema, { email: '' });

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
    <AdminDialog title="生成邀请" description="请仅将邀请链接交给受邀人。" busy={busy} onClose={onClose}>
      {error && <ErrorAlert>{error}</ErrorAlert>}
      <form noValidate onSubmit={handleSubmit(submit)}>
        <Label>
          成员邮箱
          <Input {...register('email')} type="email" aria-invalid={!!errors.email} />
        </Label>
        {errors.email?.message && <ErrorAlert>{errors.email.message}</ErrorAlert>}
        <Button disabled={busy}>生成</Button>
      </form>
      {url && (
        <Label>
          邀请链接（过期时间见邀请列表）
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
      record={members}
      hasEditOptions
      onSaved={refreshNavigation}
      toolbar={({ refresh, revision }) => (
        <>
          {(editable || nav.owner) && (
            <div className="actions">
              {editable && (
                <Button type="button" onClick={() => setDialog({ kind: 'invite' })}>
                  邀请成员
                </Button>
              )}
              {nav.owner && (
                <>
                  <Button variant="outline" onClick={() => setDialog({ kind: 'owner' })}>
                    交接所有者
                  </Button>
                  <Button variant="outline" onClick={() => setDialog({ kind: 'invitations' })}>
                    管理邀请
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
            查看有效权限
          </DropdownMenuItem>
        )
      }
    />
  );
}

function RoleFields({ editor, setEditor, options }: RecordFieldsProps) {
  const { name, multi, set } = recordFields(editor, setEditor);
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

  const choice = (node: MenuNodeChoice) => (
    <Label key={node.id} className="check">
      <FieldCheckbox
        checked={nodeIds.includes(node.id)}
        onChange={(event) => toggle(node, event.target.checked)}
      />
      {node.name}
      {!node.enabled && '（已停用）'}
    </Label>
  );

  return (
    <>
      {name()}
      <fieldset>
        <legend>菜单与按钮</legend>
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
              已失效的授权项（{id}）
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
          '保留的历史授权',
          grants.map((key) => ({ id: key, name: key })),
        )}
      <Label>
        成员目录的数据范围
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
          {Object.entries(scopeLabels)
            .filter(([key]) => key !== 'union')
            .map(([key, label]) => (
              <FieldOption key={key} value={key}>
                {label}
              </FieldOption>
            ))}
        </FieldSelect>
      </Label>
      {dataScope === 'custom' && multi('dataDepartmentIds', '指定可见部门', options.departments || [])}
    </>
  );
}

const roles = {
  key: 'roles',
  title: '角色',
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
    { label: '数据范围', cell: (r: RecordRow) => scopeLabels[String(r.dataScope ?? '')] ?? '—' },
    {
      label: '指定部门',
      cell: (r: RecordRow, o: RecordOptions) => names(o, 'departments', r.dataDepartmentIds),
    },
  ],
  details: (r: RecordRow, o: RecordOptions) => [
    ['数据范围', scopeLabels[String(r.dataScope ?? '')] ?? '—'],
    ['指定部门', names(o, 'departments', r.dataDepartmentIds)],
    ['菜单与按钮', names(o, 'menuNodes', r.nodeIds)],
    ['历史授权', readGrants(r.grants).join('、')],
  ],
};

/**
 * 根据租户可授予权限编辑角色，保存后刷新导航。
 */
export function RolesPage() {
  const { base, heading, editable, nav, t, refreshNavigation } = useTenantWorkspace();
  return (
    <RecordsPage
      {...{ base, heading, editable, t }}
      record={roles}
      onSaved={refreshNavigation}
      grants={nav.grants}
    />
  );
}

function DepartmentFields({ editor, setEditor, options }: RecordFieldsProps) {
  const { name, select } = recordFields(editor, setEditor);
  return (
    <>
      {name()}
      {select(
        'parent',
        '上级组织',
        (options.departments || []).filter((x) => x.id !== editor.id),
      )}
    </>
  );
}

const departments = {
  key: 'departments',
  title: '组织',
  Fields: DepartmentFields as ComponentType<RecordFieldsProps>,
  prepare: (r: RecordRow | null) => ({
    name: r?.name ?? '',
    parent: typeof readData(r).parent === 'string' ? readData(r).parent : '',
  }),
  columns: [
    {
      label: '上级组织',
      cell: (r: RecordRow, o: RecordOptions) => names(o, 'departments', readData(r).parent) || '顶层组织',
    },
  ],
  details: (r: RecordRow, o: RecordOptions) => [
    ['上级组织', names(o, 'departments', readData(r).parent) || '—'],
  ],
};

/**
 * 在组织树和部门列表之间切换，新增和编辑共用弹窗编辑器。
 */
export function DepartmentsPage() {
  const { base, heading, editable, t } = useTenantWorkspace();
  const [view, setView] = useState<'tree' | 'list'>('tree');
  return (
    <RecordsPage
      {...{ base, heading, editable, t }}
      record={departments}
      showList={view === 'list'}
      above={({ edit, revision }) => (
        <>
          <div className="mb-6 flex flex-wrap gap-2" role="group" aria-label="组织展示方式">
            <Button
              type="button"
              variant={view === 'tree' ? 'default' : 'outline'}
              aria-pressed={view === 'tree'}
              onClick={() => setView('tree')}
            >
              组织树
            </Button>
            <Button
              type="button"
              variant={view === 'list' ? 'default' : 'outline'}
              aria-pressed={view === 'list'}
              onClick={() => setView('list')}
            >
              组织列表
            </Button>
          </div>
          {view === 'tree' && <OrganizationTree {...{ base, edit, revision }} />}
        </>
      )}
    />
  );
}
