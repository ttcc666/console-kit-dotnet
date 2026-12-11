// 管理租户岗位字典（新增、编辑、删除与详情查看）。
import { type FormEvent, useState } from 'react';
import { Plus, Trash2 } from 'lucide-react';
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
import { useTenancyT } from './localization';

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
  const t = useTenancyT();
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
      title={t('positions.title')}
      description={t('positions.description')}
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
            <Plus />
            {t('positions.create')}
          </Button>
        )
      }
    >
      {error && !editor && <ErrorAlert>{error}</ErrorAlert>}
      {detail && (
        <AdminDialog title={t('positions.view')} onClose={() => setDetail(null)}>
          <Details
            items={[
              [t('positions.name'), detail.name],
              [t('positions.code'), detail.code],
              [t('field.status'), detail.active ? t('status.enabled') : t('status.disabled')],
              [t('field.description'), detail.description],
            ]}
          />
        </AdminDialog>
      )}
      {editor && can('save') && (
        <AdminDialog
          title={editor.id === 'new' ? t('positions.create') : t('positions.edit')}
          busy={pending}
          onClose={() => setEditor(null)}
        >
          <form key={editor.id} onSubmit={save}>
            {error && <ErrorAlert>{error}</ErrorAlert>}
            <div className="grid gap-4 sm:grid-cols-2">
              <Label>
                {t('positions.name')}
                <Input name="name" maxLength={120} defaultValue={editor.name} required />
              </Label>
              <Label>
                {t('positions.code')}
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
              {t('field.description')}
              <Textarea name="description" maxLength={300} defaultValue={editor.description} />
            </Label>
            <Label className="check">
              <FieldCheckbox name="active" defaultChecked={editor.active !== false && editor.active !== 0} />
              {t('status.enabled')}
            </Label>
            <div className="actions">
              <Button disabled={pending}>{t('action.save')}</Button>
              <Button type="button" variant="outline" disabled={pending} onClick={() => setEditor(null)}>
                {t('action.cancel')}
              </Button>
            </div>
          </form>
        </AdminDialog>
      )}
      {remove && can('delete') && (
        <ConfirmBar
          title={t('positions.delete_title', { name: remove.name ?? '' })}
          busy={pending}
          close={() => setRemove(null)}
          confirm={() => commit(() => removeTenantPosition(base, remove.id))}
        >
          {t('positions.delete_description')}
        </ConfirmBar>
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('positions.search')} />}
        emptyText={t('positions.empty')}
        resource={resource}
        name={t('positions.title')}
        headers={[t('field.name'), t('positions.code'), t('field.status'), t('field.actions')]}
        rows={items}
        render={(row) => [
          row.name,
          row.code,
          <Badge variant={row.active ? 'secondary' : 'outline'}>
            {row.active ? t('status.enabled') : t('status.disabled')}
          </Badge>,
          <RowActions name={row.name}>
            <DropdownMenuItem onSelect={() => setDetail(row)}>{t('action.view')}</DropdownMenuItem>
            {can('save') && (
              <DropdownMenuItem
                disabled={pending}
                onSelect={() => {
                  setError('');
                  setRemove(null);
                  setEditor(row);
                }}
              >
                {t('action.edit')}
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
                <Trash2 />
                {t('action.delete')}
              </DropdownMenuItem>
            )}
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}
