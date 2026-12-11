// 上传表格后先展示服务端预检结果，再按批次确认或取消导入。
import { Check, Eye, FileDown, FileSpreadsheet, Upload, X } from 'lucide-react';
import { type FormEvent, useState } from 'react';
import { usePageActions } from '@/shared/page-actions';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import {
  RowActions,
  AdminDialog,
  Details,
  FetchState,
  Pager,
  Panel,
  RecordsTable,
  timestamp,
  PageSearch,
  usePageSearch,
} from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { Label } from '@/components/ui/label';
import { FieldCheckbox, FieldSelect, FieldOption, ErrorAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { useTenantWorkspace } from '@/shared/workspace-context';
import { Input } from '@/components/ui/input';
import {
  cancelTransferBatch,
  commitTransferBatch,
  downloadTransferBatchErrors,
  downloadTransferSpreadsheet,
  fetchTransferBatchDetail,
  fetchTransferBatches,
  previewTransferUpload,
} from './api';

const alert = (error: string) => (error ? <ErrorAlert>{error}</ErrorAlert> : null);
/**
 * 按数据类型展示导入导出、历史批次和预检结果；提交前单独展示所选批次。
 */
export function TransferCenter({
  base,
  onCommitted,
}: {
  base: string;
  onCommitted?: (provider: string) => void;
}) {
  const { t } = useTenantWorkspace();
  const can = usePageActions();
  const [page, setPage] = useState(1);
  const [batch, setBatch] = useState<string | null>(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [provider, setProvider] = useState('');
  const [upload, setUpload] = useState(false);
  const search = usePageSearch(page, setPage);
  const tenant = tenantFromBase(base);

  const resource = useGeneratedResource(operationPath('listTransfers', { tenant }, search.params), (signal) =>
    fetchTransferBatches(base, search.params, signal),
  );
  const sub = useGeneratedResource(
    batch ? operationPath('getTransferBatch', { tenant, id: batch }) : null,
    (signal) => fetchTransferBatchDetail(base, batch!, signal),
  );

  const providers = resource.data?.providers ?? [];
  const active = providers.find((item) => item.key === provider) || providers[0];
  const batchStatus = (status: string) => {
    const keys: Record<string, string> = {
      ready: 'files.batch.ready',
      invalid: 'files.batch.invalid',
      committed: 'files.batch.committed',
      cancelled: 'files.batch.cancelled',
      expired: 'files.batch.expired',
    };
    return keys[status] ? t(keys[status]) : status;
  };

  async function act(fn: () => Promise<unknown>) {
    setError('');
    setBusy(true);
    try {
      await fn();
    } catch (ex: unknown) {
      setError(asError(ex).message);
    } finally {
      setBusy(false);
    }
  }

  async function preview(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!active) return;
    const body = new FormData(e.currentTarget);
    const replace = body.has('replace');
    const literalQuotes = body.has('literalQuotes') ? 'on' : undefined;
    const file = body.get('file');
    if (!(file instanceof File) || !file.size) {
      setError(t('files.select_data_file'));
      return;
    }
    if (resource.data?.maxFileBytes && file.size > resource.data.maxFileBytes) {
      setError(t('files.file_too_large_server'));
      return;
    }
    await act(async () => {
      const created = await previewTransferUpload(base, active.key, file, replace, literalQuotes);
      setUpload(false);
      setBatch(created.id);
      setPage(1);
      resource.reload();
    });
  }

  async function update(action: 'commit' | 'cancel') {
    if (!batch) return;
    await act(async () => {
      try {
        if (action === 'commit') {
          await commitTransferBatch(base, batch);
          if (sub.data?.provider) onCommitted?.(sub.data.provider);
        } else {
          await cancelTransferBatch(base, batch);
        }
      } finally {
        sub.reload();
        resource.reload();
      }
    });
  }

  function exportFile(format: 'csv' | 'xlsx') {
    if (!active) return;
    void act(() => downloadTransferSpreadsheet(base, active.key, format));
  }

  const item = sub.data;
  return (
    <Panel title={t('files.transfer_title')} description={t('files.transfer_description')}>
      {!upload && !batch && alert(error)}
      {active && (
        <>
          <Label>
            {t('files.data_type')}
            <FieldSelect value={active.key} onChange={(e) => setProvider(e.target.value)}>
              {providers.map((entry) => (
                <FieldOption key={entry.key} value={entry.key}>
                  {entry.label}
                </FieldOption>
              ))}
            </FieldSelect>
          </Label>
          <div className="actions mb-4">
            {can('export') && (
              <>
                <Button type="button" variant="outline" disabled={busy} onClick={() => exportFile('csv')}>
                  <FileDown data-icon="inline-start" aria-hidden="true" />
                  {t('files.export_csv')}
                </Button>
                <Button type="button" variant="outline" disabled={busy} onClick={() => exportFile('xlsx')}>
                  <FileSpreadsheet data-icon="inline-start" aria-hidden="true" />
                  {t('files.export_excel')}
                </Button>
              </>
            )}
            {can('preview') && active.canImport && (
              <Button
                type="button"
                onClick={() => {
                  setError('');
                  setUpload(true);
                }}
              >
                <Upload data-icon="inline-start" aria-hidden="true" />
                {t('files.preview_new_file')}
              </Button>
            )}
          </div>
        </>
      )}
      {upload && active && (
        <AdminDialog
          title={t('files.transfer_preview_title', { name: active.label })}
          busy={busy}
          onClose={() => setUpload(false)}
        >
          {alert(error)}
          <p className="text-sm text-muted-foreground">
            {t('files.preview_columns', {
              columns: active.columns.join('、'),
            })}
          </p>
          <form onSubmit={preview}>
            <Label>
              {t('files.csv_xlsx_file')}
              <Input type="file" accept=".csv,.xlsx" required name="file" />
            </Label>
            <Label className="check">
              <FieldCheckbox name="replace" />
              {t('files.allow_update_existing')}
            </Label>
            <Label className="check">
              <FieldCheckbox name="literalQuotes" value="on" />
              {t('files.preserve_csv_quotes')}
            </Label>
            <Button disabled={busy}>
              <Eye data-icon="inline-start" aria-hidden="true" />
              {t('files.start_preview')}
            </Button>
          </form>
        </AdminDialog>
      )}
      {batch && (
        <AdminDialog
          title={t('files.view_batch')}
          busy={busy}
          wide
          onClose={() => {
            setBatch(null);
            setError('');
          }}
        >
          {alert(error)}
          <FetchState resource={sub}>
            {item && (
              <>
                <Details
                  items={[
                    [t('files.file'), item.filename],
                    [t('files.status'), batchStatus(item.status)],
                    [t('files.total_rows'), item.rows],
                    [t('files.created_rows'), item.create],
                    [t('files.updated_rows'), item.update],
                    [t('files.error_rows'), item.errorCount],
                  ]}
                />
                {item.errors.length > 0 && (
                  <>
                    <RecordsTable
                      name={t('files.preview_errors')}
                      headers={[t('files.row_number'), t('files.error')]}
                      rows={item.errors}
                      render={(err) => [err.row, err.error]}
                    />
                    {can('errors') && (
                      <Button
                        type="button"
                        variant="outline"
                        disabled={busy}
                        onClick={() => act(() => downloadTransferBatchErrors(base, batch))}
                      >
                        <FileDown data-icon="inline-start" aria-hidden="true" />
                        {t('files.download_error_report')}
                      </Button>
                    )}
                  </>
                )}
                {item.status === 'ready' && (can('commit') || can('cancel')) && (
                  <div className="actions mt-3">
                    {can('commit') && (
                      <Button type="button" disabled={busy} onClick={() => update('commit')}>
                        <Check data-icon="inline-start" aria-hidden="true" />
                        {t('files.commit_import')}
                      </Button>
                    )}
                    {can('cancel') && (
                      <Button
                        type="button"
                        variant="outline"
                        disabled={busy}
                        onClick={() => update('cancel')}
                      >
                        <X data-icon="inline-start" aria-hidden="true" />
                        {t('files.cancel_batch')}
                      </Button>
                    )}
                  </div>
                )}
              </>
            )}
          </FetchState>
        </AdminDialog>
      )}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('files.search_batch')} />}
        resource={resource}
        name={t('files.transfer_batches')}
        headers={[t('files.file'), t('files.status'), t('files.time'), t('files.actions')]}
        rows={resource.data?.items ?? []}
        render={(row) => [
          row.filename,
          batchStatus(row.status),
          timestamp(row.at),
          <RowActions name={row.filename}>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setBatch(row.id);
              }}
            >
              <Eye aria-hidden="true" />
              {t('files.view')}
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />
    </Panel>
  );
}
