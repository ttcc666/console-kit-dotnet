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
import { Copy, Eye, FileDown, HardDrive, Link2, Trash2, Upload } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Badge } from '@/components/ui/badge';
import { bytes } from '@/shared/format';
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
      setNotice(`已复制${label}：${full}`);
    } catch {
      setNotice(`${label}：${full}`);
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
      setError('请选择文件。');
      return;
    }
    if (data?.maxFileBytes != null && file.size > data.maxFileBytes) {
      setError('此文件超出单次上传大小限制。');
      return;
    }
    const provider = String(body.get('provider') ?? '');
    if (await act(() => uploadTenantFile(base, file, provider || undefined), '文件已上传。')) {
      form.reset();
      setUploading(false);
    }
  }

  return (
    <Panel
      title="文件管理"
      description="文件按租户和权限隔离；下载只通过受保护的服务端接口。"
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
            <Upload />
            上传文件
          </Button>
        )
      }
    >
      {error && !uploading && !remove && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      {data && (
        <div className="mb-4 flex flex-wrap gap-3 text-sm text-muted-foreground">
          <Badge variant="outline">
            <HardDrive />
            {data.usageIsScoped ? '可见文件用量' : '租户用量'} {bytes(data.usageBytes)}
            {!data.usageIsScoped ? ' / ' + bytes(data.quotaBytes) : ''}
          </Badge>
          <Badge variant="outline">单文件上限 {bytes(data.maxFileBytes)}</Badge>
        </div>
      )}
      {preview && (
        <AdminDialog title={`查看大图 · ${preview.name}`} onClose={() => setPreview(null)}>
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
        <AdminDialog title="查看文件" onClose={() => setDetail(null)}>
          <Details
            items={[
              ['文件名', detail.name],
              ['大小', bytes(detail.size)],
              ['存储', detail.provider],
              ['上传时间', timestamp(detail.createdAt)],
            ]}
          />
        </AdminDialog>
      )}
      {uploading && data && can('upload') && (data.canUpload ?? editable) && (
        <AdminDialog title="上传文件" busy={pending} onClose={() => setUploading(false)}>
          <form onSubmit={upload}>
            {error && <ErrorAlert>{error}</ErrorAlert>}
            <Label>
              选择文件
              <Input type="file" name="file" required />
            </Label>
            {providers.length > 0 && (
              <Label>
                存储位置
                <FieldSelect name="provider">
                  <FieldOption value="">使用服务器默认存储</FieldOption>
                  {providers.filter(Boolean).map((name) => (
                    <FieldOption key={name} value={name}>
                      {name}
                    </FieldOption>
                  ))}
                </FieldSelect>
              </Label>
            )}
            <Button disabled={pending}>
              <Upload />
              上传
            </Button>
          </form>
        </AdminDialog>
      )}
      {remove && (
        <ConfirmDialog
          title={`永久删除「${remove.name}」？`}
          description="删除后无法通过管理界面恢复此文件。"
          busy={pending}
          error={error}
          onClose={() => {
            setRemove(null);
            setError('');
          }}
          onConfirm={() => act(() => removeTenantFile(base, remove.id), '文件已删除。')}
        />
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label="文件名" />}
        emptyText="暂无记录。"
        resource={resource}
        name="文件"
        headers={['名称', '大小', '存储', '上传时间', '操作']}
        rows={items}
        render={(row) => [
          row.name,
          bytes(row.size),
          row.provider,
          timestamp(row.createdAt),
          <RowActions name={row.name}>
            <DropdownMenuItem onSelect={() => setDetail(row)}>查看</DropdownMenuItem>
            {row.isImage && (
              <DropdownMenuItem onSelect={() => setPreview(row)}>
                <Eye />
                查看大图
              </DropdownMenuItem>
            )}
            {can('download') && (
              <>
                <DropdownMenuItem
                  disabled={pending}
                  onSelect={() =>
                    copyText(row.protectedUrl || base + '/files/' + esc(row.id) + '/download', '受保护地址')
                  }
                >
                  <Copy />
                  复制受保护地址
                </DropdownMenuItem>
                <DropdownMenuItem
                  disabled={pending}
                  onSelect={() =>
                    act(async () => {
                      const res = await issueFileShareLink(base, row.id, 15);
                      await copyText(res.url, '临时签名地址（15分钟有效）');
                    })
                  }
                >
                  <Link2 />
                  复制临时签名链接
                </DropdownMenuItem>
              </>
            )}
            {can('download') && (
              <DropdownMenuItem
                disabled={pending}
                onSelect={() => act(() => downloadTenantFile(base, row.id, row.name))}
              >
                <FileDown />
                下载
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
                删除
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
                setError(cause instanceof Error ? cause.message : 'PDF 下载失败。');
              }
            }}
          >
            <FileDown /> 字典 PDF
          </Button>
        )}
        {transfersHref && (
          <Button variant="outline" size="lg" className="h-11" asChild>
            <a href={transfersHref}>打开导入导出中心</a>
          </Button>
        )}
      </div>
      {error && <ErrorAlert>{error}</ErrorAlert>}
    </div>
  );
}
