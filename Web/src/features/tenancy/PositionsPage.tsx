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
      title="岗位管理"
      description="岗位用于成员标签；权限仍由角色和数据范围独立决定。"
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
            新建岗位
          </Button>
        )
      }
    >
      {error && !editor && <ErrorAlert>{error}</ErrorAlert>}
      {detail && (
        <AdminDialog title="查看岗位" onClose={() => setDetail(null)}>
          <Details
            items={[
              ['岗位名称', detail.name],
              ['岗位编码', detail.code],
              ['状态', detail.active ? '启用' : '停用'],
              ['说明', detail.description],
            ]}
          />
        </AdminDialog>
      )}
      {editor && can('save') && (
        <AdminDialog
          title={editor.id === 'new' ? '新建岗位' : '编辑岗位'}
          busy={pending}
          onClose={() => setEditor(null)}
        >
          <form key={editor.id} onSubmit={save}>
            {error && <ErrorAlert>{error}</ErrorAlert>}
            <div className="grid gap-4 sm:grid-cols-2">
              <Label>
                岗位名称
                <Input name="name" maxLength={120} defaultValue={editor.name} required />
              </Label>
              <Label>
                岗位编码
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
              说明
              <Textarea name="description" maxLength={300} defaultValue={editor.description} />
            </Label>
            <Label className="check">
              <FieldCheckbox name="active" defaultChecked={editor.active !== false && editor.active !== 0} />
              启用
            </Label>
            <div className="actions">
              <Button disabled={pending}>保存</Button>
              <Button type="button" variant="outline" disabled={pending} onClick={() => setEditor(null)}>
                取消
              </Button>
            </div>
          </form>
        </AdminDialog>
      )}
      {remove && can('delete') && (
        <ConfirmBar
          title={`删除岗位「${remove.name}」？`}
          busy={pending}
          close={() => setRemove(null)}
          confirm={() => commit(() => removeTenantPosition(base, remove.id))}
        >
          如果仍有成员使用这个岗位，服务器会拒绝删除。
        </ConfirmBar>
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label="岗位名称或编码" />}
        emptyText="暂无岗位。"
        resource={resource}
        name="岗位"
        headers={['名称', '编码', '状态', '操作']}
        rows={items}
        render={(row) => [
          row.name,
          row.code,
          <Badge variant={row.active ? 'secondary' : 'outline'}>{row.active ? '启用' : '停用'}</Badge>,
          <RowActions name={row.name}>
            <DropdownMenuItem onSelect={() => setDetail(row)}>查看</DropdownMenuItem>
            {can('save') && (
              <DropdownMenuItem
                disabled={pending}
                onSelect={() => {
                  setError('');
                  setRemove(null);
                  setEditor(row);
                }}
              >
                编辑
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
                删除
              </DropdownMenuItem>
            )}
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}
