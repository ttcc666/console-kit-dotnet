// 展示通知投递批次的状态、详情和重试操作。
import { type FormEvent, useState } from 'react';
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

const audienceNames: Record<AudienceKind, string> = {
  user: '单个成员',
  role: '角色成员',
  department: '组织成员',
  all: '全租户',
};

const statusNames: Record<string, string> = {
  queued: '排队中',
  sending: '发送中',
  complete: '已写入收件箱',
  partial: '部分失败',
  failed: '失败',
};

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
  const allowedAudiences: [AudienceKind, string][] = owner
    ? (Object.entries(audienceNames) as [AudienceKind, string][])
    : [['user', audienceNames.user]];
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
      setInfo('通知已进入队列；可查看投递进度和已读人数。');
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
      title="站内消息投递"
      description="可追踪每批投递进度和已读人数。站内投递不发送邮件或短信。"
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
            撰写通知
          </Button>
        )
      }
    >
      {info && <StatusAlert>{info}</StatusAlert>}
      <PageSearch search={search} label="通知标题" />
      {compose && can('send') && (
        <AdminDialog
          title={draft ? '核对通知内容' : '撰写通知'}
          description="只有确认后，通知才会进入投递队列。"
          busy={busy}
          onClose={close}
        >
          {failure(error)}
          {draft && !draft.editing ? (
            <>
              <Details
                items={[
                  ['标题', draft.title],
                  ['收件范围', audienceNames[draft.audience]],
                  ['选择对象', targets.find((t) => t.id === draft.target)?.name],
                  ['正文', draft.body],
                ]}
              />
              <div className="actions mt-4">
                <Button type="button" disabled={busy} onClick={send}>
                  确认投递
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  disabled={busy}
                  onClick={() => setDraft({ ...draft, editing: true })}
                >
                  返回编辑
                </Button>
              </div>
            </>
          ) : null}
          {(!draft || draft.editing) && (
            <form onSubmit={stage} className={draft?.editing ? 'mt-4' : ''}>
              <Label>
                收件范围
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
                  收件对象
                  <FieldSelect
                    required
                    key={audience}
                    name="target"
                    defaultValue={draft?.audience === audience ? draft.target || '' : ''}
                  >
                    <FieldOption value="">请选择</FieldOption>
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
                标题
                <Input name="title" required maxLength={120} defaultValue={draft?.title} />
              </Label>
              {flatCategories.length > 0 && (
                <Label>
                  消息分类（可选）
                  <FieldSelect name="categoryId" defaultValue={draft?.categoryId || ''}>
                    <FieldOption value="">未分类</FieldOption>
                    {flatCategories.map((cat) => (
                      <FieldOption key={cat.id} value={cat.id}>
                        {cat.label}
                      </FieldOption>
                    ))}
                  </FieldSelect>
                </Label>
              )}
              <Label>
                内容
                <Textarea name="body" required maxLength={2000} defaultValue={draft?.body} />
              </Label>
              <Button disabled={busy}>预览投递</Button>
            </form>
          )}
        </AdminDialog>
      )}
      {detail && (
        <AdminDialog
          title="查看投递批次"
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
                    ['标题', current.item.title],
                    ['分类', current.categoryName || '未分类'],
                    ['范围', audienceNames[current.item.audience as AudienceKind] ?? current.item.audience],
                    ['状态', statusNames[current.item.status] || current.item.status],
                    ['已投递', current.item.receiptCount],
                    ['失败', current.item.failedCount],
                    ['已读', current.readCount],
                    ['内容', current.body],
                  ]}
                />
                <div className="mt-4">
                  <h3 className="mb-2 text-sm font-medium">收件人已读明细</h3>
                  <RecordsTable
                    resource={recipientsResource}
                    name="收件人明细"
                    emptyText="暂无收件人回执。"
                    headers={['收件人', '状态', '送达时间', '已读时间']}
                    rows={recipientsResource.data?.items ?? []}
                    render={(r) => [
                      r.email,
                      r.seen ? '已读' : '未读',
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
                    重试投递
                  </Button>
                )}
              </>
            )}
          </FetchState>
        </AdminDialog>
      )}
      <RecordsTable
        resource={list}
        name="通知投递"
        headers={['标题', '范围', '状态', '创建时间', '操作']}
        rows={list.data?.items ?? []}
        render={(row) => [
          row.title,
          audienceNames[row.audience as AudienceKind] ?? row.audience,
          statusNames[row.status] || row.status,
          timestamp(row.createdAt),
          <RowActions name={row.title}>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setRecipientPage(1);
                setDetail(row.id);
              }}
            >
              查看
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      <Pager page={page} result={list.data} select={setPage} busy={list.busy} />
    </Panel>
  );
}
