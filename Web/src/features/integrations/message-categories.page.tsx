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
  const { base, editable, nav } = useTenantWorkspace();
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
      setNotice(editor.isNew ? '消息分类已创建。' : '消息分类已更新。');
      setEditor(null);
      resource.reload();
    } catch (err) {
      setError(err instanceof Error ? err.message : '保存失败。');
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
      setNotice('消息分类已删除。');
      resource.reload();
    } catch (err) {
      setError(err instanceof Error ? err.message : '删除失败。');
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title="消息分类"
      description="维护最多 2 级的自定义消息分类，供站内消息投递时选择。"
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
            新增分类
          </Button>
        )
      }
    >
      {error && !editor && !removing && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      {editor && (
        <AdminDialog
          title={editor.isNew ? '新增消息分类' : '编辑消息分类'}
          busy={busy}
          onClose={() => setEditor(null)}
        >
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <form onSubmit={save} className="space-y-3">
            <Label>
              上级分类（留空为一级分类）
              <FieldSelect
                value={editor.parentId ?? ''}
                onChange={(e) => setEditor({ ...editor, parentId: e.target.value })}
              >
                <FieldOption value="">无（一级分类）</FieldOption>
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
              分类名称
              <Input
                required
                maxLength={80}
                value={editor.name}
                onChange={(e) => setEditor({ ...editor, name: e.target.value })}
              />
            </Label>
            <Label>
              分类编码
              <Input
                required
                maxLength={64}
                value={editor.code}
                onChange={(e) => setEditor({ ...editor, code: e.target.value })}
              />
            </Label>
            <Label>
              排序权重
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
              已启用
            </Label>
            <Button type="submit" disabled={busy}>
              保存
            </Button>
          </form>
        </AdminDialog>
      )}
      {removing && (
        <ConfirmDialog
          title={`删除消息分类「${removing.name}」？`}
          description="若该分类下仍有二级分类或已被消息记录引用，将无法删除。"
          busy={busy}
          error={error}
          onClose={() => {
            setRemoving(null);
            setError('');
          }}
          onConfirm={confirmDelete}
        />
      )}
      <FetchState resource={resource} empty={!ordered.length} emptyText="暂无消息分类。">
        <RecordsTable
          name="消息分类"
          headers={['分类名称', '编码', '层级', '排序', '状态', '操作']}
          rows={ordered}
          render={(row) => [
            <span style={{ paddingInlineStart: row.depth * 20 }}>
              {row.depth ? '└ ' : ''}
              {row.name}
            </span>,
            row.code,
            row.depth ? '二级' : '一级',
            row.sortOrder,
            <Badge variant="outline">{row.enabled ? '已启用' : '已停用'}</Badge>,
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
                  添加二级分类
                </DropdownMenuItem>
              )}
              {canWrite && (
                <DropdownMenuItem
                  onSelect={() => {
                    setError('');
                    setEditor({ ...row, isNew: false });
                  }}
                >
                  编辑
                </DropdownMenuItem>
              )}
              {canWrite && (
                <DropdownMenuItem
                  onSelect={() => {
                    setError('');
                    setRemoving(row);
                  }}
                >
                  删除
                </DropdownMenuItem>
              )}
            </RowActions>,
          ]}
        />
      </FetchState>
    </Panel>
  );
}
