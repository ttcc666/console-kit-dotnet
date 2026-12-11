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
import { Eye, Pencil, Plus, Save, Send, Trash2, X } from 'lucide-react';
import { useTenantWorkspace } from '@/shared/workspace-context';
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
  const { t } = useTenantWorkspace();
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
      setError(err instanceof Error ? err.message : t('realtime.operation_failed'));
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
      title={t('realtime.announcements')}
      description={t('realtime.announcements_description')}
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
            <Plus data-icon="inline-start" aria-hidden="true" />
            {t('realtime.publish_announcement')}
          </Button>
        )
      }
    >
      {error && !editing && <ErrorAlert>{error}</ErrorAlert>}
      {can('publish') && !canPublish && resource.data && (
        <p className="note">{t('realtime.publish_disabled')}</p>
      )}
      {detail && (
        <AdminDialog title={t('realtime.view_announcement')} onClose={() => setDetail(null)}>
          <Details
            items={[
              [t('realtime.title'), detail.title],
              [t('realtime.author'), detail.author],
              [t('realtime.published_at'), timestamp(detail.at)],
              [t('realtime.content'), detail.body],
            ]}
          />
        </AdminDialog>
      )}
      {editing && can(editing.id ? 'edit' : 'publish') && (
        <AdminDialog
          title={editing.id ? t('realtime.edit_announcement') : t('realtime.publish_announcement')}
          busy={pending}
          onClose={() => setEditing(null)}
        >
          <form key={editing.id || 'new'} onSubmit={publish}>
            {error && <ErrorAlert>{error}</ErrorAlert>}
            <Label>
              {t('realtime.title')}
              <Input required name="title" maxLength={120} defaultValue={editing.title} />
            </Label>
            <Label>
              {t('realtime.content')}
              <Textarea required name="body" rows={6} maxLength={5000} defaultValue={editing.body} />
            </Label>
            <div className="actions">
              <Button disabled={pending}>
                {editing.id ? (
                  <Save data-icon="inline-start" aria-hidden="true" />
                ) : (
                  <Send data-icon="inline-start" aria-hidden="true" />
                )}
                {editing.id ? t('realtime.save') : t('realtime.publish')}
              </Button>
              <Button type="button" variant="outline" onClick={() => setEditing(null)} disabled={pending}>
                <X data-icon="inline-start" aria-hidden="true" />
                {t('realtime.cancel')}
              </Button>
            </div>
          </form>
        </AdminDialog>
      )}
      {remove && can('delete') && (
        <ConfirmBar
          title={t('realtime.delete_announcement', { title: remove.title })}
          busy={pending}
          close={() => setRemove(null)}
          confirm={() => commit(() => removeAnnouncement(base, remove.id))}
        />
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('realtime.search_announcement')} />}
        emptyText={t('realtime.no_announcements')}
        resource={resource}
        name={t('realtime.announcements')}
        headers={[t('realtime.title'), t('realtime.published_at'), t('realtime.actions')]}
        rows={items}
        render={(row) => [
          row.title,
          timestamp(row.at),
          <RowActions name={row.title}>
            <DropdownMenuItem onSelect={() => setDetail(row)}>
              <Eye aria-hidden="true" />
              {t('realtime.view')}
            </DropdownMenuItem>
            {editable && can('edit') && (
              <DropdownMenuItem
                onSelect={() => {
                  setError('');
                  setRemove(null);
                  setEditing(row);
                }}
                aria-label={t('realtime.edit_announcement', { title: row.title })}
              >
                <Pencil aria-hidden="true" />
                {t('realtime.edit')}
              </DropdownMenuItem>
            )}
            {editable && can('delete') && (
              <DropdownMenuItem
                onSelect={() => {
                  setError('');
                  setEditing(null);
                  setRemove(row);
                }}
                aria-label={t('realtime.delete_announcement', { title: row.title })}
              >
                <Trash2 aria-hidden="true" />
                {t('realtime.delete')}
              </DropdownMenuItem>
            )}
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}
