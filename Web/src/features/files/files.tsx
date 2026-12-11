// 处理文件上传、下载、删除及字典报表导出。
import { type FormEvent, useState } from 'react';
import {
  RowActions,
  AdminDialog,
  ConfirmDialog,
  Details,
  esc,
  Pager,
  Panel,
  RecordsTable,
  timestamp,
  PageSearch,
  usePageSearch,
} from '@/shared/admin';
import { usePageActions } from '@/shared/page-actions';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { useGeneratedResource } from '@/shared/api/query';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { asError } from '@/shared/api/client';
import { Label } from '@/components/ui/label';
import { FieldSelect, FieldOption, ErrorAlert, StatusAlert } from '@/components/console-fields';
import {
  ArrowLeftRight,
  Copy,
  Eye,
  FileDown,
  FileText,
  HardDrive,
  Link2,
  Trash2,
  Upload,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Badge } from '@/components/ui/badge';
import { bytes } from '@/shared/format';
import { useTenantWorkspace } from '@/shared/workspace-context';
import {
  downloadTenantDictionaryPdf,
  downloadTenantFile,
  fetchFileInventory,
  type FileItem,
  issueFileShareLink,
  removeTenantFile,
  uploadTenantFile,
} from './api';

/**
 * 展示可见文件、用量和大小限制，协调上传、下载与删除确认。
 */
export function Files({
  base,
  editable,
  changed,
}: {
  base: string;
  editable: boolean;
  changed?: () => void;
}) {
  const { t } = useTenantWorkspace();
  const can = usePageActions();
  const [page, setPage] = useState(1);
  const [pending, setPending] = useState(false);
  const [remove, setRemove] = useState<FileItem | null>(null);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [detail, setDetail] = useState<FileItem | null>(null);
  const [preview, setPreview] = useState<FileItem | null>(null);
  const [uploading, setUploading] = useState(false);

  async function copyText(url: string, label: string) {
    const full = url.startsWith('http') ? url : location.origin + url;
    try {
      await navigator.clipboard.writeText(full);
      setNotice(t('files.copied_link', { label, url: full }));
    } catch {
      setNotice(t('files.link_value', { label, url: full }));
    }
  }

  const search = usePageSearch(page, setPage);
  const tenant = tenantFromBase(base);
  const resource = useGeneratedResource(operationPath('listFiles', { tenant }, search.params), (signal) =>
    fetchFileInventory(base, search.params, signal),
  );
  const data = resource.data;
  const items = data?.items ?? [];
  const providers = data?.providers ?? [];

  async function act(fn: () => Promise<unknown>, note = '') {
    setPending(true);
    setError('');
    setNotice('');
    try {
      await fn();
      if (note) {
        setNotice(note);
        resource.reload();
        changed?.();
      }
      setRemove(null);
      return true;
    } catch (err: unknown) {
      setError(asError(err).message);
      return false;
    } finally {
      setPending(false);
    }
  }

  async function upload(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const body = new FormData(form);
    const file = body.get('file');
    if (!(file instanceof File) || !file.size) {
      setError(t('files.select_file'));
      return;
    }
    if (data?.maxFileBytes != null && file.size > data.maxFileBytes) {
      setError(t('files.file_too_large'));
      return;
    }
    const provider = String(body.get('provider') ?? '');
    if (await act(() => uploadTenantFile(base, file, provider || undefined), t('files.uploaded'))) {
      form.reset();
      setUploading(false);
    }
  }

  return (
    <Panel
      title={t('files.title')}
      description={t('files.description')}
      action={
        data &&
        can('upload') &&
        (data.canUpload ?? editable) && (
          <Button
            type="button"
            onClick={() => {
              setError('');
              setUploading(true);
            }}
          >
            <Upload data-icon="inline-start" aria-hidden="true" />
            {t('files.upload_file')}
          </Button>
        )
      }
    >
      {error && !uploading && !remove && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      {data && (
        <div className="mb-4 flex flex-wrap gap-3 text-sm text-muted-foreground">
          <Badge variant="outline">
            <HardDrive aria-hidden="true" />
            {data.usageIsScoped ? t('files.visible_usage') : t('files.tenant_usage')} {bytes(data.usageBytes)}
            {!data.usageIsScoped ? ' / ' + bytes(data.quotaBytes) : ''}
          </Badge>
          <Badge variant="outline">
            <FileText aria-hidden="true" />
            {t('files.max_file_size')} {bytes(data.maxFileBytes)}
          </Badge>
        </div>
      )}
      {preview && (
        <AdminDialog
          title={t('files.preview_title', { name: preview.name })}
          onClose={() => setPreview(null)}
        >
          <div className="flex max-h-[70vh] items-center justify-center overflow-auto">
            <img
              src={base + '/files/' + esc(preview.id) + '/download?inline=true'}
              alt={preview.name}
              className="max-h-[65vh] max-w-full rounded border object-contain"
            />
          </div>
        </AdminDialog>
      )}
      {detail && (
        <AdminDialog title={t('files.view_file')} onClose={() => setDetail(null)}>
          <Details
            items={[
              [t('files.name'), detail.name],
              [t('files.size'), bytes(detail.size)],
              [t('files.storage'), detail.provider],
              [t('files.upload_time'), timestamp(detail.createdAt)],
            ]}
          />
        </AdminDialog>
      )}
      {uploading && data && can('upload') && (data.canUpload ?? editable) && (
        <AdminDialog title={t('files.upload_file')} busy={pending} onClose={() => setUploading(false)}>
          <form onSubmit={upload}>
            {error && <ErrorAlert>{error}</ErrorAlert>}
            <Label>
              {t('files.choose_file')}
              <Input type="file" name="file" required />
            </Label>
            {providers.length > 0 && (
              <Label>
                {t('files.storage_location')}
                <FieldSelect name="provider">
                  <FieldOption value="">{t('files.default_storage')}</FieldOption>
                  {providers.filter(Boolean).map((name) => (
                    <FieldOption key={name} value={name}>
                      {name}
                    </FieldOption>
                  ))}
                </FieldSelect>
              </Label>
            )}
            <Button disabled={pending}>
              <Upload data-icon="inline-start" aria-hidden="true" />
              {t('files.upload')}
            </Button>
          </form>
        </AdminDialog>
      )}
      {remove && (
        <ConfirmDialog
          title={t('files.delete_title', { name: remove.name })}
          description={t('files.delete_description')}
          busy={pending}
          error={error}
          onClose={() => {
            setRemove(null);
            setError('');
          }}
          onConfirm={() => act(() => removeTenantFile(base, remove.id), t('files.deleted'))}
        />
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('files.search_name')} />}
        emptyText={t('files.empty')}
        resource={resource}
        name={t('files.records')}
        headers={[
          t('files.name'),
          t('files.size'),
          t('files.storage'),
          t('files.upload_time'),
          t('files.actions'),
        ]}
        rows={items}
        render={(row) => [
          row.name,
          bytes(row.size),
          row.provider,
          timestamp(row.createdAt),
          <RowActions name={row.name}>
            <DropdownMenuItem onSelect={() => setDetail(row)}>
              <Eye aria-hidden="true" />
              {t('files.view')}
            </DropdownMenuItem>
            {row.isImage && (
              <DropdownMenuItem onSelect={() => setPreview(row)}>
                <Eye />
                {t('files.view_image')}
              </DropdownMenuItem>
            )}
            {can('download') && (
              <>
                <DropdownMenuItem
                  disabled={pending}
                  onSelect={() =>
                    copyText(
                      row.protectedUrl || base + '/files/' + esc(row.id) + '/download',
                      t('files.protected_link'),
                    )
                  }
                >
                  <Copy />
                  {t('files.copy_protected_link')}
                </DropdownMenuItem>
                <DropdownMenuItem
                  disabled={pending}
                  onSelect={() =>
                    act(async () => {
                      const res = await issueFileShareLink(base, row.id, 15);
                      await copyText(res.url, t('files.signed_link_15m'));
                    })
                  }
                >
                  <Link2 />
                  {t('files.copy_signed_link')}
                </DropdownMenuItem>
              </>
            )}
            {can('download') && (
              <DropdownMenuItem
                disabled={pending}
                onSelect={() => act(() => downloadTenantFile(base, row.id, row.name))}
              >
                <FileDown />
                {t('files.download')}
              </DropdownMenuItem>
            )}
            {can('delete') && (row.canDelete ?? editable) && (
              <DropdownMenuItem
                disabled={pending}
                onSelect={() => {
                  setError('');
                  setRemove(row);
                }}
              >
                <Trash2 />
                {t('files.delete')}
              </DropdownMenuItem>
            )}
          </RowActions>,
        ]}
      />
      {data && <Pager page={page} result={data} select={setPage} />}
    </Panel>
  );
}

/**
 * 展示字典报表导出入口，并通过下载适配器获取报表。
 */
export function DictionaryReport({ base, transfersHref }: { base: string; transfersHref?: string }) {
  const { t } = useTenantWorkspace();
  const can = usePageActions();
  const [error, setError] = useState('');
  return (
    <div className="mb-5 space-y-3">
      <div className="flex flex-col gap-3 sm:flex-row sm:flex-wrap">
        {can('export') && (
          <Button
            variant="outline"
            size="lg"
            className="h-11"
            onClick={async () => {
              setError('');
              try {
                await downloadTenantDictionaryPdf(base);
              } catch (cause: unknown) {
                setError(cause instanceof Error ? cause.message : t('files.pdf_download_failed'));
              }
            }}
          >
            <FileDown data-icon="inline-start" aria-hidden="true" />
            {t('files.dictionary_pdf')}
          </Button>
        )}
        {transfersHref && (
          <Button variant="outline" size="lg" className="h-11" asChild>
            <a href={transfersHref}>
              <ArrowLeftRight data-icon="inline-start" aria-hidden="true" />
              {t('files.open_transfers')}
            </a>
          </Button>
        )}
      </div>
      {error && <ErrorAlert>{error}</ErrorAlert>}
    </div>
  );
}
