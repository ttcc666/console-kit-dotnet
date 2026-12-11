// 管理租户岗位字典（新增、编辑、删除与详情查看）。
import { type FormEvent, useState } from 'react';
import { Eye, Pencil, Plus, Save, Trash2, X } from 'lucide-react';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { Badge } from '@/components/ui/badge';
import { Label } from '@/components/ui/label';
import { FieldCheckbox, ErrorAlert } from '@/components/console-fields';
import {
  RowActions,
  AdminDialog,
  ConfirmBar,
  Details,
  Pager,
  Panel,
  RecordsTable,
  PageSearch,
  usePageSearch,
} from '@/shared/admin';
import { usePageActions } from '@/shared/page-actions';
import { asError } from '@/shared/api/client';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { fetchPositions, removeTenantPosition, saveTenantPosition } from './api';
import { useWorkspace } from '@/shared/workspace-context';

type PositionDraft = {
  id: string;
  name?: string;
  code?: string;
  description?: string;
  active?: boolean | number;
};

/**
 * 分页展示岗位，并协调岗位编辑、删除和结果刷新。
 */
export function Positions({ base, changed }: { base: string; changed?: () => void }) {
  const { t } = useWorkspace();
  const can = usePageActions();
  const [page, setPage] = useState(1);
  const [editor, setEditor] = useState<PositionDraft | null>(null);
  const [remove, setRemove] = useState<PositionDraft | null>(null);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState('');
  const [detail, setDetail] = useState<PositionDraft | null>(null);
  const search = usePageSearch(page, setPage);
  const tenant = tenantFromBase(base);

  const resource = useGeneratedResource(operationPath('listPositions', { tenant }, search.params), (signal) =>
    fetchPositions(base, search.params, signal),
  );
  const items = resource.data?.items ?? [];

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

  function save(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!editor) return;
    const form = new FormData(e.currentTarget);
    commit(() =>
      saveTenantPosition(base, editor.id, {
        name: String(form.get('name') ?? ''),
        code: String(form.get('code') ?? ''),
        description: String(form.get('description') ?? '') || null,
        active: form.has('active'),
      }),
    );
  }

  return (
    <Panel
      title={t('tenancy.positions.title')}
      description={t('tenancy.positions.description')}
      action={
        can('save') && (
          <Button
            type="button"
            size="sm"
            onClick={() => {
              setError('');
              setEditor({ id: 'new', active: true });
              setRemove(null);
            }}
          >
            <Plus data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.positions.create')}
          </Button>
        )
      }
    >
      {error && !editor && <ErrorAlert>{error}</ErrorAlert>}
      {detail && (
        <AdminDialog title={t('tenancy.positions.view')} onClose={() => setDetail(null)}>
          <Details
            items={[
              [t('tenancy.positions.name'), detail.name],
              [t('tenancy.positions.code'), detail.code],
              [
                t('tenancy.field.status'),
                detail.active ? t('tenancy.status.enabled') : t('tenancy.status.disabled'),
              ],
              [t('tenancy.field.description'), detail.description],
            ]}
          />
        </AdminDialog>
      )}
      {editor && can('save') && (
        <AdminDialog
          title={editor.id === 'new' ? t('tenancy.positions.create') : t('tenancy.positions.edit')}
          busy={pending}
          onClose={() => setEditor(null)}
        >
          <form key={editor.id} onSubmit={save}>
            {error && <ErrorAlert>{error}</ErrorAlert>}
            <div className="grid gap-4 sm:grid-cols-2">
              <Label>
                {t('tenancy.positions.name')}
                <Input name="name" maxLength={120} defaultValue={editor.name} required />
              </Label>
              <Label>
                {t('tenancy.positions.code')}
                <Input
                  name="code"
                  maxLength={40}
                  pattern="[a-zA-Z0-9][a-zA-Z0-9_\-]*"
                  defaultValue={editor.code}
                  required
                />
              </Label>
            </div>
            <Label>
              {t('tenancy.field.description')}
              <Textarea name="description" maxLength={300} defaultValue={editor.description} />
            </Label>
            <Label className="check">
              <FieldCheckbox name="active" defaultChecked={editor.active !== false && editor.active !== 0} />
              {t('tenancy.status.enabled')}
            </Label>
            <div className="actions">
              <Button disabled={pending}>
                <Save data-icon="inline-start" aria-hidden="true" />
                {t('tenancy.action.save')}
              </Button>
              <Button type="button" variant="outline" disabled={pending} onClick={() => setEditor(null)}>
                <X data-icon="inline-start" aria-hidden="true" />
                {t('tenancy.action.cancel')}
              </Button>
            </div>
          </form>
        </AdminDialog>
      )}
      {remove && can('delete') && (
        <ConfirmBar
          title={t('tenancy.positions.delete_title', { name: remove.name ?? '' })}
          busy={pending}
          close={() => setRemove(null)}
          confirm={() => commit(() => removeTenantPosition(base, remove.id))}
        >
          {t('tenancy.positions.delete_description')}
        </ConfirmBar>
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('tenancy.positions.search')} />}
        emptyText={t('tenancy.positions.empty')}
        resource={resource}
        name={t('tenancy.positions.title')}
        headers={[
          t('tenancy.field.name'),
          t('tenancy.positions.code'),
          t('tenancy.field.status'),
          t('tenancy.field.actions'),
        ]}
        rows={items}
        render={(row) => [
          row.name,
          row.code,
          <Badge variant={row.active ? 'secondary' : 'outline'}>
            {row.active ? t('tenancy.status.enabled') : t('tenancy.status.disabled')}
          </Badge>,
          <RowActions name={row.name}>
            <DropdownMenuItem onSelect={() => setDetail(row)}>
              <Eye aria-hidden="true" />
              {t('tenancy.action.view')}
            </DropdownMenuItem>
            {can('save') && (
              <DropdownMenuItem
                disabled={pending}
                onSelect={() => {
                  setError('');
                  setRemove(null);
                  setEditor(row);
                }}
              >
                <Pencil aria-hidden="true" />
                {t('tenancy.action.edit')}
              </DropdownMenuItem>
            )}
            {can('delete') && (
              <DropdownMenuItem
                disabled={pending}
                onSelect={() => {
                  setError('');
                  setEditor(null);
                  setRemove(row);
                }}
              >
                <Trash2 aria-hidden="true" />
                {t('tenancy.action.delete')}
              </DropdownMenuItem>
            )}
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}
