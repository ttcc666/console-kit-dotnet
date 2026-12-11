// 展示通知投递批次的状态、详情和重试操作。
import { Eye, Pencil, RefreshCw, Send } from 'lucide-react';
import { type FormEvent, useState } from 'react';
import { useTenantWorkspace } from '@/shared/workspace-context';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { usePageActions } from '@/shared/page-actions';
import {
  RowActions,
  AdminDialog,
  Details,
  FetchState,
  Pager,
  Panel,
  PageSearch,
  usePageSearch,
  RecordsTable,
  timestamp,
} from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { Label } from '@/components/ui/label';
import { FieldSelect, FieldOption, ErrorAlert, StatusAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import {
  fetchDeliveries,
  fetchDeliveryDetail,
  fetchDeliveryOptions,
  fetchDeliveryRecipients,
  retryTenantDelivery,
  sendTenantDelivery,
} from './api';

type AudienceKind = 'user' | 'role' | 'department' | 'all';

const failure = (error: string) => (error ? <ErrorAlert>{error}</ErrorAlert> : null);

type DeliveryDraft = {
  requestId: string;
  audience: AudienceKind;
  title: string;
  body: string;
  target: string | null;
  categoryId?: string | null;
  editing?: boolean;
};

/**
 * 浏览通知投递进度、收件与已读计数，在确认草稿后创建批次或重试原批次。
 */
export function DeliveryCenter({
  base,
  owner,
  onChanged,
}: {
  base: string;
  owner: boolean;
  onChanged?: () => void;
}) {
  const { t } = useTenantWorkspace();
  const can = usePageActions();
  const [page, setPage] = useState(1);
  const [recipientPage, setRecipientPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const [detail, setDetail] = useState<string | null>(null);
  const [compose, setCompose] = useState(false);
  const [draft, setDraft] = useState<DeliveryDraft | null>(null);
  const [audience, setAudience] = useState<AudienceKind>('user');
  const [error, setError] = useState('');
  const [info, setInfo] = useState('');
  const [busy, setBusy] = useState(false);
  const tenant = tenantFromBase(base);

  const list = useGeneratedResource(
    operationPath('listDelivery', { tenant }, search.params),
    (signal) => fetchDeliveries(base, search.params, signal),
    { poll: 7000 },
  );
  const record = useGeneratedResource(
    detail ? operationPath('getDelivery', { tenant, id: detail }) : null,
    (signal) => fetchDeliveryDetail(base, detail!, signal),
    { poll: 7000 },
  );
  const recipientsResource = useGeneratedResource(
    detail
      ? operationPath('listDeliveryRecipients', { tenant, id: detail }, { page: recipientPage, pageSize: 10 })
      : null,
    (signal) => fetchDeliveryRecipients(base, detail!, { page: recipientPage, pageSize: 10 }, signal),
  );
  const deliveryOptions = useGeneratedResource(
    compose && can('send') ? operationPath('getDeliveryOptions', { tenant }) : null,
    (signal) => fetchDeliveryOptions(base, signal),
  );

  const options = deliveryOptions.data;
  const flatCategories = (options?.categories ?? []).flatMap((root) => [
    { id: root.id, label: root.name },
    ...(root.children ?? []).map((child) => ({ id: child.id, label: `${root.name} / ${child.name}` })),
  ]);
  const targets =
    audience === 'user'
      ? (options?.recipients ?? [])
      : audience === 'role'
        ? (options?.roles ?? [])
        : (options?.departments ?? []);
  const audienceName = (key: AudienceKind) => {
    const labels: Record<AudienceKind, string> = {
      user: 'integrations.audience.user',
      role: 'integrations.audience.role',
      department: 'integrations.audience.department',
      all: 'integrations.audience.all',
    };
    return t(labels[key]);
  };
  const statusName = (status: string) => {
    const labels: Record<string, string> = {
      queued: 'integrations.delivery.status.queued',
      sending: 'integrations.delivery.status.sending',
      complete: 'integrations.delivery.status.complete',
      partial: 'integrations.delivery.status.partial',
      failed: 'integrations.delivery.status.failed',
    };
    const key = labels[status];
    return key ? t(key) : status;
  };
  const allowedAudiences: [AudienceKind, string][] = owner
    ? (['user', 'role', 'department', 'all'] as AudienceKind[]).map((key) => [key, audienceName(key)])
    : [['user', audienceName('user')]];
  const current = record.data;

  function close() {
    setCompose(false);
    setDraft(null);
    setError('');
  }

  function stage(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const fields = new FormData(e.currentTarget);
    setError('');
    const target = String(fields.get('target') ?? '');
    const categoryId = String(fields.get('categoryId') ?? '');
    setDraft({
      requestId: crypto.randomUUID(),
      audience,
      title: String(fields.get('title') ?? ''),
      body: String(fields.get('body') ?? ''),
      target: target || null,
      categoryId: categoryId || null,
    });
  }

  async function act(fn: () => Promise<void>) {
    setBusy(true);
    setError('');
    setInfo('');
    try {
      await fn();
    } catch (ex: unknown) {
      setError(asError(ex).message);
    } finally {
      setBusy(false);
    }
  }

  async function send() {
    await act(async () => {
      if (!draft) return;
      const queued = await sendTenantDelivery(base, draft);
      close();
      setInfo(t('integrations.delivery.queued_info'));
      setDetail(queued.id);
      setPage(1);
      list.reload();
      onChanged?.();
    });
  }

  async function retry() {
    if (!detail) return;
    await act(async () => {
      await retryTenantDelivery(base, detail);
      record.reload();
      list.reload();
    });
  }

  return (
    <Panel
      title={t('integrations.delivery.title')}
      description={t('integrations.delivery.description')}
      action={
        can('send') && (
          <Button
            type="button"
            onClick={() => {
              setError('');
              setInfo('');
              setAudience('user');
              setCompose(true);
            }}
          >
            <Send data-icon="inline-start" aria-hidden="true" />
            {t('integrations.delivery.compose')}
          </Button>
        )
      }
    >
      {info && <StatusAlert>{info}</StatusAlert>}
      <PageSearch search={search} label={t('integrations.delivery.search')} />
      {compose && can('send') && (
        <AdminDialog
          title={draft ? t('integrations.delivery.review') : t('integrations.delivery.compose')}
          description={t('integrations.delivery.review_description')}
          busy={busy}
          onClose={close}
        >
          {failure(error)}
          {draft && !draft.editing ? (
            <>
              <Details
                items={[
                  [t('integrations.title'), draft.title],
                  [t('integrations.delivery.audience'), audienceName(draft.audience)],
                  [
                    t('integrations.delivery.target'),
                    targets.find((target) => target.id === draft.target)?.name,
                  ],
                  [t('integrations.content'), draft.body],
                ]}
              />
              <div className="actions mt-4">
                <Button type="button" disabled={busy} onClick={send}>
                  <Send data-icon="inline-start" aria-hidden="true" />
                  {t('integrations.delivery.confirm')}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  disabled={busy}
                  onClick={() => setDraft({ ...draft, editing: true })}
                >
                  <Pencil data-icon="inline-start" aria-hidden="true" />
                  {t('integrations.delivery.back_edit')}
                </Button>
              </div>
            </>
          ) : null}
          {(!draft || draft.editing) && (
            <form onSubmit={stage} className={draft?.editing ? 'mt-4' : ''}>
              <Label>
                {t('integrations.delivery.audience')}
                <FieldSelect value={audience} onChange={(e) => setAudience(e.target.value as AudienceKind)}>
                  {allowedAudiences.map(([key, label]) => (
                    <FieldOption key={key} value={key}>
                      {label}
                    </FieldOption>
                  ))}
                </FieldSelect>
              </Label>
              {audience !== 'all' && (
                <Label>
                  {t('integrations.delivery.target')}
                  <FieldSelect
                    required
                    key={audience}
                    name="target"
                    defaultValue={draft?.audience === audience ? draft.target || '' : ''}
                  >
                    <FieldOption value="">{t('integrations.select')}</FieldOption>
                    {targets.map((row) => (
                      <FieldOption key={row.id} value={row.id}>
                        {row.name}
                      </FieldOption>
                    ))}
                  </FieldSelect>
                </Label>
              )}
              {audience !== 'all' && deliveryOptions.error && failure(deliveryOptions.error.message)}
              <Label>
                {t('integrations.title')}
                <Input name="title" required maxLength={120} defaultValue={draft?.title} />
              </Label>
              {flatCategories.length > 0 && (
                <Label>
                  {t('integrations.delivery.category_optional')}
                  <FieldSelect name="categoryId" defaultValue={draft?.categoryId || ''}>
                    <FieldOption value="">{t('integrations.delivery.uncategorized')}</FieldOption>
                    {flatCategories.map((cat) => (
                      <FieldOption key={cat.id} value={cat.id}>
                        {cat.label}
                      </FieldOption>
                    ))}
                  </FieldSelect>
                </Label>
              )}
              <Label>
                {t('integrations.content')}
                <Textarea name="body" required maxLength={2000} defaultValue={draft?.body} />
              </Label>
              <Button disabled={busy}>
                <Eye data-icon="inline-start" aria-hidden="true" />
                {t('integrations.delivery.preview')}
              </Button>
            </form>
          )}
        </AdminDialog>
      )}
      {detail && (
        <AdminDialog
          title={t('integrations.delivery.view_batch')}
          busy={busy}
          onClose={() => {
            setDetail(null);
            setError('');
          }}
        >
          {failure(error)}
          <FetchState resource={record}>
            {current && (
              <>
                <Details
                  items={[
                    [t('integrations.title'), current.item.title],
                    [
                      t('integrations.delivery.category'),
                      current.categoryName || t('integrations.delivery.uncategorized'),
                    ],
                    [
                      t('integrations.delivery.audience'),
                      audienceName(current.item.audience as AudienceKind),
                    ],
                    [t('integrations.status'), statusName(current.item.status)],
                    [t('integrations.delivery.delivered'), current.item.receiptCount],
                    [t('integrations.delivery.failed'), current.item.failedCount],
                    [t('integrations.delivery.read'), current.readCount],
                    [t('integrations.content'), current.body],
                  ]}
                />
                <div className="mt-4">
                  <h3 className="mb-2 text-sm font-medium">
                    {t('integrations.delivery.recipient_receipts')}
                  </h3>
                  <RecordsTable
                    resource={recipientsResource}
                    name={t('integrations.delivery.recipient_details')}
                    emptyText={t('integrations.delivery.no_receipts')}
                    headers={[
                      t('integrations.recipient'),
                      t('integrations.status'),
                      t('integrations.delivery.delivered_at'),
                      t('integrations.delivery.read_at'),
                    ]}
                    rows={recipientsResource.data?.items ?? []}
                    render={(r) => [
                      r.email,
                      r.seen ? t('integrations.delivery.read') : t('integrations.delivery.unread'),
                      timestamp(r.deliveredAt),
                      r.readAt ? timestamp(r.readAt) : '—',
                    ]}
                  />
                  <Pager
                    page={recipientPage}
                    result={recipientsResource.data}
                    select={setRecipientPage}
                    busy={recipientsResource.busy}
                  />
                </div>
                {owner && can('retry') && ['failed', 'partial'].includes(current.item.status) && (
                  <Button type="button" className="mt-4" disabled={busy} onClick={retry}>
                    <RefreshCw data-icon="inline-start" aria-hidden="true" />
                    {t('integrations.delivery.retry')}
                  </Button>
                )}
              </>
            )}
          </FetchState>
        </AdminDialog>
      )}
      <RecordsTable
        resource={list}
        name={t('integrations.delivery.records')}
        headers={[
          t('integrations.title'),
          t('integrations.delivery.audience'),
          t('integrations.status'),
          t('integrations.created_at'),
          t('integrations.actions'),
        ]}
        rows={list.data?.items ?? []}
        render={(row) => [
          row.title,
          audienceName(row.audience as AudienceKind),
          statusName(row.status),
          timestamp(row.createdAt),
          <RowActions name={row.title}>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setRecipientPage(1);
                setDetail(row.id);
              }}
            >
              <Eye aria-hidden="true" />
              {t('integrations.view')}
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      <Pager page={page} result={list.data} select={setPage} busy={list.busy} />
    </Panel>
  );
}
