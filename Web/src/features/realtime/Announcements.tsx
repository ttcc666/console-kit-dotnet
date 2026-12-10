// 管理租户公告列表、草稿及删除确认。
import { useState, type FormEvent } from 'react';
import {
  AdminDialog,
  ConfirmBar,
  Details,
  Pager,
  PageSearch,
  Panel,
  RecordsTable,
  RowActions,
  timestamp,
  usePageSearch,
} from '@/shared/admin';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { usePageActions } from '@/shared/page-actions';
import { ErrorAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Textarea } from '@/components/ui/textarea';
import { Plus, Trash2 } from 'lucide-react';
import { fetchAnnouncements, removeAnnouncement, saveAnnouncement, type Announcement } from './api';

type AnnouncementDraft = { id?: string; title?: string; body?: string };

export function Announcements({
  base,
  revision,
  changed,
}: {
  base: string;
  revision: number;
  changed?: () => void;
}) {
  const can = usePageActions();
  const tenant = tenantFromBase(base);
  const [page, setPage] = useState(1);
  const [editing, setEditing] = useState<AnnouncementDraft | null>(null);
  const [remove, setRemove] = useState<Announcement | null>(null);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState('');
  const [detail, setDetail] = useState<Announcement | null>(null);
  const search = usePageSearch(page, setPage);
  const resource = useGeneratedResource(
    operationPath('listAnnouncements', { tenant }, search.params),
    (signal) => fetchAnnouncements(base, search.params, signal),
    { revision },
  );
  const editable = !!resource.data?.canWrite;
  const canPublish = resource.data?.canPublish ?? editable;
  const items = resource.data?.items ?? [];

  async function commit(fn: () => Promise<unknown>) {
    setPending(true);
    setError('');
    try {
      await fn();
      setEditing(null);
      setRemove(null);
      resource.reload();
      changed?.();
    } catch (err) {
      setError(err instanceof Error ? err.message : '操作失败。');
    } finally {
      setPending(false);
    }
  }

  function publish(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!editing) return;
    const form = new FormData(e.currentTarget);
    commit(() =>
      saveAnnouncement(base, editing.id, {
        title: String(form.get('title') ?? ''),
        body: String(form.get('body') ?? ''),
      }),
    );
  }

  return (
    <Panel
      title="公告"
      description="同一租户内共享；实时连接正常时，新公告会自动刷新。"
      action={
        can('publish') &&
        canPublish && (
          <Button
            type="button"
            size="sm"
            onClick={() => {
              setError('');
              setRemove(null);
              setEditing({});
            }}
          >
            <Plus />
            发布公告
          </Button>
        )
      }
    >
      {error && !editing && <ErrorAlert>{error}</ErrorAlert>}
      {can('publish') && !canPublish && resource.data && <p className="note">当前配置禁止发布新公告。</p>}
      {detail && (
        <AdminDialog title="查看公告" onClose={() => setDetail(null)}>
          <Details
            items={[
              ['标题', detail.title],
              ['作者', detail.author],
              ['发布日期', timestamp(detail.at)],
              ['正文', detail.body],
            ]}
          />
        </AdminDialog>
      )}
      {editing && can(editing.id ? 'edit' : 'publish') && (
        <AdminDialog
          title={editing.id ? '编辑公告' : '发布公告'}
          busy={pending}
          onClose={() => setEditing(null)}
        >
          <form key={editing.id || 'new'} onSubmit={publish}>
            {error && <ErrorAlert>{error}</ErrorAlert>}
            <Label>
              标题
              <Input required name="title" maxLength={120} defaultValue={editing.title} />
            </Label>
            <Label>
              正文
              <Textarea required name="body" rows={6} maxLength={5000} defaultValue={editing.body} />
            </Label>
            <div className="actions">
              <Button disabled={pending}>{editing.id ? '保存' : '发布'}</Button>
              <Button type="button" variant="outline" onClick={() => setEditing(null)} disabled={pending}>
                取消
              </Button>
            </div>
          </form>
        </AdminDialog>
      )}
      {remove && can('delete') && (
        <ConfirmBar
          title={`删除公告「${remove.title}」？`}
          busy={pending}
          close={() => setRemove(null)}
          confirm={() => commit(() => removeAnnouncement(base, remove.id))}
        />
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label="公告标题或正文" />}
        emptyText="当前没有公告。"
        resource={resource}
        name="公告"
        headers={['标题', '发布时间', '操作']}
        rows={items}
        render={(row) => [
          row.title,
          timestamp(row.at),
          <RowActions name={row.title}>
            <DropdownMenuItem onSelect={() => setDetail(row)}>查看</DropdownMenuItem>
            {editable && can('edit') && (
              <DropdownMenuItem
                onSelect={() => {
                  setError('');
                  setRemove(null);
                  setEditing(row);
                }}
                aria-label={'编辑公告 ' + row.title}
              >
                编辑
              </DropdownMenuItem>
            )}
            {editable && can('delete') && (
              <DropdownMenuItem
                onSelect={() => {
                  setError('');
                  setEditing(null);
                  setRemove(row);
                }}
                aria-label={'删除公告 ' + row.title}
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
