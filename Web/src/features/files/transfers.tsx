// 上传表格后先展示服务端预检结果，再按批次确认或取消导入。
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
const batchStatuses: Record<string, string> = {
  ready: '等待提交',
  invalid: '存在错误',
  committed: '已导入',
  cancelled: '已取消',
  expired: '已过期，请重新预检',
};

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
      setError('请选择数据文件。');
      return;
    }
    if (resource.data?.maxFileBytes && file.size > resource.data.maxFileBytes) {
      setError('文件超过服务器允许的大小。');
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
    <Panel title="数据转移" description="先预检数据并保存批次；核对后再提交，不会在预检时覆盖记录。">
      {!upload && !batch && alert(error)}
      {active && (
        <>
          <Label>
            数据类型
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
                  导出 CSV
                </Button>
                <Button type="button" variant="outline" disabled={busy} onClick={() => exportFile('xlsx')}>
                  导出 Excel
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
                预检新文件
              </Button>
            )}
          </div>
        </>
      )}
      {upload && active && (
        <AdminDialog title={'预检 · ' + active.label} busy={busy} onClose={() => setUpload(false)}>
          {alert(error)}
          <p className="text-sm text-muted-foreground">
            字段：{active.columns.join('、')}。建议先导出样例核对格式。
          </p>
          <form onSubmit={preview}>
            <Label>
              CSV / XLSX 文件
              <Input type="file" accept=".csv,.xlsx" required name="file" />
            </Label>
            <Label className="check">
              <FieldCheckbox name="replace" />
              允许更新已存在的条目
            </Label>
            <Label className="check">
              <FieldCheckbox name="literalQuotes" value="on" />
              旧版或外部 CSV：保留单元格原始前导单引号
            </Label>
            <Button disabled={busy}>开始预检</Button>
          </form>
        </AdminDialog>
      )}
      {batch && (
        <AdminDialog
          title="查看导入批次"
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
                    ['文件', item.filename],
                    ['状态', batchStatuses[item.status] ?? item.status],
                    ['总行数', item.rows],
                    ['新增', item.create],
                    ['更新', item.update],
                    ['错误行', item.errorCount],
                  ]}
                />
                {item.errors.length > 0 && (
                  <>
                    <RecordsTable
                      name="预检错误"
                      headers={['行号', '错误']}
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
                        下载错误报告
                      </Button>
                    )}
                  </>
                )}
                {item.status === 'ready' && (can('commit') || can('cancel')) && (
                  <div className="actions mt-3">
                    {can('commit') && (
                      <Button type="button" disabled={busy} onClick={() => update('commit')}>
                        确认提交导入
                      </Button>
                    )}
                    {can('cancel') && (
                      <Button
                        type="button"
                        variant="outline"
                        disabled={busy}
                        onClick={() => update('cancel')}
                      >
                        取消该批次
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
        toolbar={<PageSearch search={search} label="文件、来源或状态" />}
        resource={resource}
        name="导入批次"
        headers={['文件', '状态', '时间', '操作']}
        rows={resource.data?.items ?? []}
        render={(row) => [
          row.filename,
          batchStatuses[row.status] ?? row.status,
          timestamp(row.at),
          <RowActions name={row.filename}>
            <DropdownMenuItem
              onSelect={() => {
                setError('');
                setBatch(row.id);
              }}
            >
              查看
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />
    </Panel>
  );
}
