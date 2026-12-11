import { Pencil, Plus, Save, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { usePageActions } from '@/shared/page-actions';
import { useTenantWorkspace } from '@/shared/workspace-context';
import { AdminDialog, ConfirmDialog, FetchState, Panel, RecordsTable, RowActions } from '@/shared/admin';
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
  fetchMessageCategories,
  removeMessageCategory,
  saveMessageCategory,
  type MessageCategory,
} from './api';

type CategoryDraft = MessageCategory & { isNew?: boolean };

export default function MessageCategoriesPage() {
  const { base, editable, nav, t } = useTenantWorkspace();
  const can = usePageActions();
  const canWrite = Boolean(editable || nav.owner || can('write'));
  const tenant = tenantFromBase(base);
  const resource = useGeneratedResource(operationPath('listMessageCategories', { tenant }), (signal) =>
    fetchMessageCategories(base, signal),
  );
  const flat = resource.data?.flatItems ?? [];
  const roots = flat.filter((x) => !x.parentId);
  const ordered = roots.flatMap((root) => [
    { ...root, depth: 0 },
    ...flat.filter((c) => c.parentId === root.id).map((c) => ({ ...c, depth: 1 })),
  ]);

  const [editor, setEditor] = useState<CategoryDraft | null>(null);
  const [removing, setRemoving] = useState<MessageCategory | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  async function save(e: React.FormEvent) {
    e.preventDefault();
    if (!editor) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const payload = {
        name: editor.name,
        code: editor.code,
        parentId: editor.parentId || null,
        sortOrder: Number(editor.sortOrder) || 0,
        enabled: !!editor.enabled,
      };
      await saveMessageCategory(base, editor.isNew ? null : editor.id, payload);
      setNotice(editor.isNew ? t('integrations.categories.created') : t('integrations.categories.updated'));
      setEditor(null);
      resource.reload();
    } catch (err) {
      setError(err instanceof Error ? err.message : t('integrations.categories.save_failed'));
    } finally {
      setBusy(false);
    }
  }

  async function confirmDelete() {
    if (!removing) return;
    setBusy(true);
    setError('');
    try {
      await removeMessageCategory(base, removing.id);
      setRemoving(null);
      setNotice(t('integrations.categories.deleted'));
      resource.reload();
    } catch (err) {
      setError(err instanceof Error ? err.message : t('integrations.categories.delete_failed'));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title={t('integrations.categories.title')}
      description={t('integrations.categories.description')}
      action={
        canWrite && (
          <Button
            type="button"
            onClick={() => {
              setError('');
              setEditor({
                id: '',
                parentId: '',
                name: '',
                code: '',
                sortOrder: 0,
                enabled: true,
                isNew: true,
              });
            }}
          >
            <Plus data-icon="inline-start" aria-hidden="true" />
            {t('integrations.categories.add')}
          </Button>
        )
      }
    >
      {error && !editor && !removing && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      {editor && (
        <AdminDialog
          title={
            editor.isNew ? t('integrations.categories.add_title') : t('integrations.categories.edit_title')
          }
          busy={busy}
          onClose={() => setEditor(null)}
        >
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <form onSubmit={save} className="space-y-3">
            <Label>
              {t('integrations.categories.parent')}
              <FieldSelect
                value={editor.parentId ?? ''}
                onChange={(e) => setEditor({ ...editor, parentId: e.target.value })}
              >
                <FieldOption value="">{t('integrations.categories.no_parent')}</FieldOption>
                {roots
                  .filter((r) => r.id !== editor.id)
                  .map((r) => (
                    <FieldOption key={r.id} value={r.id}>
                      {r.name}
                    </FieldOption>
                  ))}
              </FieldSelect>
            </Label>
            <Label>
              {t('integrations.categories.name')}
              <Input
                required
                maxLength={80}
                value={editor.name}
                onChange={(e) => setEditor({ ...editor, name: e.target.value })}
              />
            </Label>
            <Label>
              {t('integrations.categories.code')}
              <Input
                required
                maxLength={64}
                value={editor.code}
                onChange={(e) => setEditor({ ...editor, code: e.target.value })}
              />
            </Label>
            <Label>
              {t('integrations.categories.sort_order')}
              <Input
                type="number"
                value={editor.sortOrder}
                onChange={(e) => setEditor({ ...editor, sortOrder: Number(e.target.value) })}
              />
            </Label>
            <Label className="check">
              <FieldCheckbox
                checked={editor.enabled}
                onChange={(e) => setEditor({ ...editor, enabled: e.target.checked })}
              />
              {t('integrations.categories.enabled')}
            </Label>
            <Button type="submit" disabled={busy}>
              <Save data-icon="inline-start" aria-hidden="true" />
              {t('integrations.categories.save')}
            </Button>
          </form>
        </AdminDialog>
      )}
      {removing && (
        <ConfirmDialog
          title={t('integrations.categories.delete_title', { name: removing.name })}
          description={t('integrations.categories.delete_description')}
          busy={busy}
          error={error}
          onClose={() => {
            setRemoving(null);
            setError('');
          }}
          onConfirm={confirmDelete}
        />
      )}
      <FetchState resource={resource} empty={!ordered.length} emptyText={t('integrations.categories.empty')}>
        <RecordsTable
          name={t('integrations.categories.title')}
          headers={[
            t('integrations.categories.name'),
            t('integrations.categories.code'),
            t('integrations.categories.level'),
            t('integrations.categories.sort_order'),
            t('integrations.categories.status'),
            t('integrations.categories.actions'),
          ]}
          rows={ordered}
          render={(row) => [
            <span style={{ paddingInlineStart: row.depth * 20 }}>
              {row.depth ? '└ ' : ''}
              {row.name}
            </span>,
            row.code,
            row.depth ? t('integrations.categories.level_two') : t('integrations.categories.level_one'),
            row.sortOrder,
            <Badge variant="outline">
              {row.enabled ? t('integrations.categories.enabled') : t('integrations.categories.disabled')}
            </Badge>,
            <RowActions name={row.name}>
              {canWrite && !row.depth && (
                <DropdownMenuItem
                  onSelect={() => {
                    setError('');
                    setEditor({
                      id: '',
                      parentId: row.id,
                      name: '',
                      code: '',
                      sortOrder: 0,
                      enabled: true,
                      isNew: true,
                    });
                  }}
                >
                  <Plus aria-hidden="true" />
                  {t('integrations.categories.add_child')}
                </DropdownMenuItem>
              )}
              {canWrite && (
                <DropdownMenuItem
                  onSelect={() => {
                    setError('');
                    setEditor({ ...row, isNew: false });
                  }}
                >
                  <Pencil aria-hidden="true" />
                  {t('integrations.categories.edit')}
                </DropdownMenuItem>
              )}
              {canWrite && (
                <DropdownMenuItem
                  onSelect={() => {
                    setError('');
                    setRemoving(row);
                  }}
                >
                  <Trash2 aria-hidden="true" />
                  {t('integrations.categories.delete')}
                </DropdownMenuItem>
              )}
            </RowActions>,
          ]}
        />
      </FetchState>
    </Panel>
  );
}
