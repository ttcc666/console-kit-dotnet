// 按语言管理租户词条覆盖，并在变更后通知语言资源刷新。
import { type FormEvent, useState } from 'react';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Input } from '@/components/ui/input';
import { InputSuggestions } from '@/components/ui/input-suggestions';
import { Label } from '@/components/ui/label';
import { Textarea } from '@/components/ui/textarea';
import { Disclosure, ErrorAlert, FieldOption, FieldSelect } from '@/components/console-fields';
import {
  AdminDialog,
  Details,
  PageSearch,
  Pager,
  Panel,
  RecordsTable,
  RowActions,
  usePageSearch,
} from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { queryParams } from '@/shared/api/contracts';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { usePageActions } from '@/shared/page-actions';
import {
  fetchLocaleOverrides,
  type LocaleOverrideItem,
  removeTenantLocaleOverride,
  saveTenantLocaleOverride,
} from './api';

type LocaleDraft = { locale?: string; key?: string; value?: string };

/**
 * 管理租户界面翻译词条覆盖的查询、编辑和删除恢复。
 */
export function LanguageOverrides({ base, changed }: { base: string; changed?: () => void }) {
  const can = usePageActions();
  const tenant = tenantFromBase(base);
  const [locale, setLocale] = useState('zh-CN');
  const [draft, setDraft] = useState<LocaleDraft | null>(null);
  const [detail, setDetail] = useState<LocaleOverrideItem | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);

  const queryParamsObj = { ...search.params, locale };
  const listUrl = operationPath('listLocaleOverrides', { tenant }) + '?' + queryParams(queryParamsObj);
  const resource = useGeneratedResource(listUrl, (signal) =>
    fetchLocaleOverrides(base, queryParamsObj, signal),
  );

  function edit(row: LocaleDraft) {
    setDraft(row);
    setError('');
  }

  async function applyChange(fn: () => Promise<unknown>) {
    setBusy(true);
    setError('');
    try {
      await fn();
      setDraft(null);
      setDetail(null);
      resource.reload();
      changed?.();
    } catch (ex: unknown) {
      setError(asError(ex).message);
    } finally {
      setBusy(false);
    }
  }

  function save(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = new FormData(e.currentTarget);
    const key = String(form.get('key') ?? '');
    const value = String(form.get('value') ?? '');
    void applyChange(() => saveTenantLocaleOverride(base, { locale, key, value }));
  }

  return (
    <Panel
      title="界面翻译"
      description="此租户成员均可看到已覆盖的界面文本，请勿填写密钥或其他敏感信息。"
      action={
        can('save') &&
        resource.data?.canWrite && (
          <Button type="button" onClick={() => edit({})}>
            添加覆盖
          </Button>
        )
      }
    >
      <Label>
        翻译语言
        <FieldSelect
          value={locale}
          onChange={(e) => {
            setLocale(e.target.value);
            setDetail(null);
            setPage(1);
          }}
        >
          <FieldOption value="zh-CN">简体中文</FieldOption>
          <FieldOption value="en-US">English</FieldOption>
        </FieldSelect>
      </Label>
      {draft && (
        <AdminDialog
          title={draft.key ? '编辑翻译覆盖' : '添加翻译覆盖'}
          busy={busy}
          onClose={() => setDraft(null)}
        >
          <form onSubmit={save}>
            {error && <ErrorAlert>{error}</ErrorAlert>}
            <Label>
              消息键
              <Input
                name="key"
                required
                readOnly={!!draft.key}
                maxLength={100}
                defaultValue={draft.key}
                placeholder="nav.dashboard"
                list="known-message-keys"
              />
            </Label>
            <InputSuggestions id="known-message-keys" values={Object.keys(resource.data?.messages ?? {})} />
            <Label>
              替换文本
              <Textarea name="value" required maxLength={500} defaultValue={draft.value} />
            </Label>
            <Button disabled={busy}>保存</Button>
          </form>
        </AdminDialog>
      )}
      {detail && (
        <AdminDialog
          title="查看翻译覆盖"
          busy={busy}
          onClose={() => {
            setDetail(null);
            setError('');
          }}
        >
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <Details
            items={[
              ['语言', locale],
              ['消息键', detail.key],
              ['默认文本', resource.data?.messages?.[detail.key]],
              ['替换文本', detail.value],
            ]}
          />
          {can('delete') && resource.data?.canWrite && (
            <Disclosure className="mt-3" label="移除此覆盖">
              <Button
                type="button"
                variant="destructive"
                disabled={busy}
                onClick={() => void applyChange(() => removeTenantLocaleOverride(base, locale, detail.key))}
              >
                确认恢复默认文本
              </Button>
            </Disclosure>
          )}
        </AdminDialog>
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label="消息键或文本" />}
        resource={resource}
        name="翻译覆盖"
        headers={['消息键', '操作']}
        rows={resource.data?.items ?? []}
        render={(row) => [
          row.key,
          <RowActions name={row.key}>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setDetail(row);
              }}
            >
              查看
            </DropdownMenuItem>
            {can('save') && resource.data?.canWrite && (
              <DropdownMenuItem onSelect={() => edit(row)}>编辑</DropdownMenuItem>
            )}
          </RowActions>,
        ]}
      />
      <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />
    </Panel>
  );
}
