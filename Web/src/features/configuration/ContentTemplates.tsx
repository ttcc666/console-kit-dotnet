// 管理租户内容模板列表、只读查看、编辑草稿及模板变量预览。
import { type FormEvent, useState } from 'react';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Textarea } from '@/components/ui/textarea';
import { ErrorAlert, FieldOption, FieldSelect } from '@/components/console-fields';
import {
  AdminDialog,
  Details,
  FetchState,
  PageSearch,
  Pager,
  Panel,
  RecordsTable,
  RowActions,
  usePageSearch,
} from '@/shared/admin';
import { ApiError, asError } from '@/shared/api/client';
import { queryParams } from '@/shared/api/contracts';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { usePageActions } from '@/shared/page-actions';
import {
  createContentTemplate,
  fetchTemplateDetail,
  fetchTemplates,
  type RenderedTemplate,
  renderTemplatePreview,
  type TemplateItem,
  updateContentTemplate,
} from './api';
import { TEMPLATE_CHANNELS, TemplateHistoryDialog, templateDetailItems } from './TemplateHistoryDialog';

type TemplateDraft = {
  id?: string;
  key?: string;
  name?: string;
  channel?: string;
  subject?: string;
  body?: string;
  version?: number;
};

/**
 * 解析逐行「键=值」变量文本；格式不合法时抛出中文错误提示。
 */
function parsePreviewVariables(raw: string): Record<string, string> {
  const entries = raw
    .split(/\r?\n/)
    .filter((line) => line.trim())
    .map((line): [string, string] => {
      const eq = line.indexOf('=');
      if (eq < 1) throw new Error('请按「名称=内容」填写变量，每行一项。');
      return [line.slice(0, eq).trim(), line.slice(eq + 1)];
    });
  return Object.fromEntries(entries);
}

/**
 * 管理租户内容模板列表、预览渲染与版本回滚入口。
 */
export function ContentTemplates({ base }: { base: string }) {
  const can = usePageActions();
  const tenant = tenantFromBase(base);
  const [page, setPage] = useState(1);
  const [detailId, setDetailId] = useState<string | null>(null);
  const [editor, setEditor] = useState<TemplateDraft | null>(null);
  const [history, setHistory] = useState<TemplateItem | null>(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [preview, setPreview] = useState<RenderedTemplate | null>(null);
  const search = usePageSearch(page, setPage);

  const listUrl = operationPath('listTemplates', { tenant }) + '?' + queryParams(search.params);
  const resource = useGeneratedResource(listUrl, (signal) => fetchTemplates(base, search.params, signal));
  const detailUrl = detailId ? operationPath('getTemplate', { tenant, id: detailId }) : null;
  const readable = useGeneratedResource(detailUrl, (signal) => fetchTemplateDetail(base, detailId!, signal));

  function close() {
    setEditor(null);
    setError('');
    setPreview(null);
  }

  function edit(row: TemplateDraft = {}) {
    setEditor(row);
    setError('');
    setPreview(null);
  }

  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!editor) return;
    const form = new FormData(e.currentTarget);
    const key = String(form.get('key') ?? '');
    const name = String(form.get('name') ?? '');
    const channel = String(form.get('channel') ?? 'text');
    const subject = String(form.get('subject') ?? '');
    const body = String(form.get('body') ?? '');
    const variables = String(form.get('variables') ?? '');
    const submitEvent = e.nativeEvent as SubmitEvent;
    const isPreview = (submitEvent.submitter as HTMLButtonElement | null)?.value === 'preview';

    setBusy(true);
    setError('');
    setPreview(null);
    try {
      if (isPreview) {
        setPreview(
          await renderTemplatePreview(base, {
            channel,
            subject,
            body,
            values: parsePreviewVariables(variables),
          }),
        );
        return;
      }
      const payload = {
        key,
        name,
        channel,
        subject,
        body,
        expectedVersion: editor.version ?? null,
      };
      if (editor.id) await updateContentTemplate(base, editor.id, payload);
      else await createContentTemplate(base, payload);
      close();
      resource.reload();
    } catch (ex: unknown) {
      setError(asError(ex).message);
      if (ex instanceof ApiError && ex.status === 409) resource.reload();
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title="内容模板"
      description="模板预览不发送消息。保存会保留现有版本。"
      action={
        can('create') &&
        resource.data?.canWrite && (
          <Button type="button" onClick={() => edit()}>
            新建模板
          </Button>
        )
      }
    >
      {detailId && (
        <AdminDialog
          title="查看模板"
          description="只读查看。模板内容以纯文本显示。"
          onClose={() => setDetailId(null)}
        >
          <FetchState resource={readable}>
            {readable.data && <Details items={templateDetailItems(readable.data)} />}
          </FetchState>
        </AdminDialog>
      )}
      {editor && (
        <AdminDialog title={editor.id ? '编辑模板' : '新建模板'} busy={busy} onClose={close}>
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <form onSubmit={submit}>
            <Label>
              模板键
              <Input
                name="key"
                readOnly={!!editor.id}
                required
                pattern="[a-z][a-z0-9_.\-]{0,63}"
                defaultValue={editor.key}
              />
            </Label>
            <Label>
              模板名称
              <Input name="name" required maxLength={120} defaultValue={editor.name} />
            </Label>
            <Label>
              渠道
              <FieldSelect name="channel" defaultValue={editor.channel || 'text'}>
                {Object.entries(TEMPLATE_CHANNELS).map(([key, label]) => (
                  <FieldOption value={key} key={key}>
                    {label}
                  </FieldOption>
                ))}
              </FieldSelect>
            </Label>
            <Label>
              主题
              <Input name="subject" maxLength={120} defaultValue={editor.subject} />
            </Label>
            <Label>
              正文
              <Textarea
                name="body"
                required
                maxLength={5000}
                defaultValue={editor.body}
                placeholder="可以使用 {{name}} 作为变量"
              />
            </Label>
            <Label>
              预览变量
              <Textarea name="variables" maxLength={4096} placeholder="name=示例名字" />
            </Label>
            <div className="actions">
              {can(editor.id ? 'edit' : 'create') && (
                <Button type="submit" value="save" disabled={busy}>
                  保存
                </Button>
              )}
              {can('preview') && (
                <Button type="submit" value="preview" variant="outline" disabled={busy}>
                  预览
                </Button>
              )}
            </div>
          </form>
          {preview && (
            <div className="mt-4" role="status">
              <Details
                items={[
                  ['预览主题', preview.subject],
                  ['预览正文', preview.body],
                  ['未提供的变量', preview.missing.join('、')],
                ]}
              />
            </div>
          )}
        </AdminDialog>
      )}
      {history && (
        <TemplateHistoryDialog
          base={base}
          row={history}
          onClose={() => setHistory(null)}
          onChanged={resource.reload}
        />
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label="模板名称或键" />}
        resource={resource}
        name="内容模板"
        headers={['名称', '键', '渠道', '版本', '操作']}
        rows={resource.data?.items ?? []}
        render={(row) => [
          row.name,
          row.key,
          TEMPLATE_CHANNELS[row.channel] ?? row.channel,
          row.version,
          <RowActions name={row.name}>
            <DropdownMenuItem onSelect={() => setDetailId(row.id)}>查看</DropdownMenuItem>
            {can('preview') && !can('edit') && (
              <DropdownMenuItem onSelect={() => edit(row)}>预览</DropdownMenuItem>
            )}
            {(can('history') || can('rollback')) && (
              <DropdownMenuItem onSelect={() => setHistory(row)}>版本</DropdownMenuItem>
            )}
            {can('edit') && resource.data?.canWrite && (
              <DropdownMenuItem onSelect={() => edit(row)}>编辑</DropdownMenuItem>
            )}
          </RowActions>,
        ]}
      />
      <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />
    </Panel>
  );
}
