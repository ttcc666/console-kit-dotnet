// 查看审计记录及定时任务的执行历史。
import { type FormEvent, useState } from 'react';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import {
  RowActions,
  useTablePreferences,
  AdminDialog,
  Details,
  Pager,
  Panel,
  RecordsTable,
  PageSearch,
  usePageSearch,
} from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { FieldSelect, FieldOption, ErrorAlert, StatusAlert } from '@/components/console-fields';
import { usePageActions } from '@/shared/page-actions';
import { Button } from '@/components/ui/button';
import {
  type AuditChange,
  type AuditLogItem,
  exportAuditCsv,
  fetchAuditEvents,
  fetchJobRuns,
  type ListAuditEventsParams,
  retryJobRun,
  triggerJobRun,
} from './api';

const date = (v: number | null | undefined) => (v ? new Date(v * 1000).toLocaleString() : '—');
const statuses: Record<string, string> = {
  queued: '排队中',
  running: '运行中',
  succeeded: '成功',
  failed: '失败',
  cancelled: '已取消',
  skipped: '已跳过',
};
const triggers: Record<string, string> = { scheduled: '定时', manual: '手动', retry: '重试' };

function LoadError({ error }: { error: string }) {
  return error ? <ErrorAlert>{error}</ErrorAlert> : null;
}

function readJSON(x: unknown) {
  if (x === null || x === undefined || x === '') return '—';
  try {
    return JSON.stringify(typeof x === 'string' ? JSON.parse(x) : x, null, 2);
  } catch {
    return String(x);
  }
}

const pretty = (v: string | null | undefined) => v ?? '—';

/**
 * 分页查看租户审计事件，按操作、时间和结果筛选，并使用相同条件导出 CSV。
 */
export function AuditExplorer({ base }: { base: string }) {
  const can = usePageActions();
  const [error, setError] = useState('');
  const [page, setPage] = useState(1);
  const [filters, setFilters] = useState<Omit<ListAuditEventsParams, 'page' | 'pageSize'>>({});
  const [selected, setSelected] = useState<AuditLogItem | null>(null);
  const [exportBusy, setExportBusy] = useState(false);
  const { pageSize } = useTablePreferences();
  const tenant = tenantFromBase(base);
  const params: ListAuditEventsParams = { page, pageSize, ...filters };

  const resource = useGeneratedResource(operationPath('listAuditEvents', { tenant }, params), (signal) =>
    fetchAuditEvents(base, params, signal),
  );
  const data = resource.data;

  function query(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const fields = new FormData(e.currentTarget);
    const next: Omit<ListAuditEventsParams, 'page' | 'pageSize'> = {};
    const q = String(fields.get('q') ?? '').trim();
    const actor = String(fields.get('actor') ?? '').trim();
    const action = String(fields.get('action') ?? '').trim();
    const outcome = String(fields.get('outcome') ?? '').trim();
    const module = String(fields.get('module') ?? '').trim();
    if (q) next.q = q;
    if (actor) next.actor = actor;
    if (action) next.action = action;
    if (outcome) next.outcome = outcome;
    if (module) next.module = module;
    const fromRaw = String(fields.get('from') ?? '');
    const toRaw = String(fields.get('to') ?? '');
    if (fromRaw) next.from = Math.floor(new Date(fromRaw).getTime() / 1000);
    if (toRaw) next.to = Math.floor(new Date(toRaw).getTime() / 1000);
    if (next.from != null && next.to != null && next.from > next.to) {
      setError('开始时间不能晚于结束时间。');
      return;
    }
    setError('');
    setPage(1);
    setFilters(next);
  }

  async function exportCsv() {
    setExportBusy(true);
    setError('');
    try {
      await exportAuditCsv(base, filters);
    } catch (e: unknown) {
      setError(asError(e).message);
    } finally {
      setExportBusy(false);
    }
  }

  const outcomeText = (value: string) => (value === 'failure' ? '失败' : '已记录');
  return (
    <Panel
      title="操作审计"
      description="按筛选条件查询当前租户。导出包含最近至多 1000 条匹配记录。"
      action={
        can('export') && (
          <Button type="button" variant="outline" disabled={exportBusy || !data} onClick={exportCsv}>
            导出筛选结果
          </Button>
        )
      }
    >
      <form onSubmit={query} className="filter-grid">
        <Label>
          关键词
          <Input name="q" type="search" maxLength={120} />
        </Label>
        <Label>
          操作者
          <Input name="actor" maxLength={120} placeholder="邮箱或部分文字" />
        </Label>
        <Label>
          操作
          <Input name="action" maxLength={120} placeholder="例如 roles.update" />
        </Label>
        <Label>
          模块
          <Input name="module" maxLength={60} placeholder="例如 roles" />
        </Label>
        <Label>
          结果
          <FieldSelect name="outcome">
            <FieldOption value="">所有结果</FieldOption>
            <FieldOption value="recorded">已记录</FieldOption>
            <FieldOption value="failure">失败</FieldOption>
          </FieldSelect>
        </Label>
        <Label>
          开始时间
          <Input name="from" type="datetime-local" />
        </Label>
        <Label>
          结束时间
          <Input name="to" type="datetime-local" />
        </Label>
        <div className="actions">
          <Button>筛选</Button>
          <Button
            variant="outline"
            type="reset"
            onClick={() => {
              setPage(1);
              setFilters({});
              setError('');
            }}
          >
            清除
          </Button>
        </div>
      </form>
      <LoadError error={error} />
      {selected && (
        <AdminDialog title="审计变更详情" wide onClose={() => setSelected(null)}>
          <Details
            items={[
              ['操作', selected.name ?? selected.action],
              ['时间', date(selected.at)],
              ['操作人', selected.actor],
              ['目标', selected.target],
              ['模块', selected.module],
              ['结果', outcomeText(selected.outcome)],
              ['IP', selected.ip || '—'],
              ['IP 归属地', selected.ipLocation || '—'],
            ]}
          />
          {selected.changes.length ? (
            <div className="mt-4">
              <RecordsTable
                name="字段变更"
                headers={['字段', '变更前', '变更后']}
                rows={selected.changes}
                render={(row: AuditChange) => [row.field, readJSON(row.before), readJSON(row.after)]}
              />
            </div>
          ) : (
            <p className="mt-4 text-sm text-muted-foreground">未记录结构化的字段变更。</p>
          )}
        </AdminDialog>
      )}
      <RecordsTable
        resource={resource}
        name="审计记录"
        headers={['时间', '操作', '操作者', 'IP 归属地', '结果', '操作详情']}
        rows={data?.items ?? []}
        render={(x) => [
          date(x.at),
          x.name ?? x.action,
          x.actor,
          x.ipLocation ? `${x.ip || ''} (${x.ipLocation})` : x.ip || '—',
          outcomeText(x.outcome),
          <RowActions name={x.name}>
            <DropdownMenuItem onSelect={() => setSelected(x)}>查看</DropdownMenuItem>
          </RowActions>,
        ]}
      />
      <Pager page={page} result={data} select={setPage} busy={resource.busy} />
    </Panel>
  );
}

/**
 * 分页展示选中任务的运行记录，提供可用的运行或重试操作。
 */
export function JobHistory({
  base,
  row,
  editable,
  onClose,
  changed,
}: {
  base: string;
  row: { id: string; name: string };
  editable: boolean;
  onClose: () => void;
  changed?: () => void;
}) {
  const can = usePageActions();
  const [error, setError] = useState('');
  const [info, setInfo] = useState('');
  const [busy, setBusy] = useState(false);
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const tenant = tenantFromBase(base);

  const resource = useGeneratedResource(
    operationPath('listJobRuns', { tenant, id: row.id }, search.params),
    (signal) => fetchJobRuns(base, row.id, search.params, signal),
    { poll: 5000 },
  );
  const data = resource.data;

  async function execute(fn: () => Promise<unknown>) {
    setBusy(true);
    setInfo('');
    setError('');
    try {
      await fn();
      setPage(1);
      setInfo('已提交，等待工作器处理。');
      resource.reload();
      changed?.();
    } catch (e: unknown) {
      setError(asError(e).message);
    } finally {
      setBusy(false);
    }
  }

  return (
    <AdminDialog title={'运行历史 · ' + row.name} wide busy={busy} onClose={onClose}>
      <div className="row">
        {editable && can('run') && (
          <Button disabled={busy} onClick={() => execute(() => triggerJobRun(base, row.id))}>
            手动运行
          </Button>
        )}
      </div>
      <LoadError error={error} />
      {info && <StatusAlert>{info}</StatusAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label="状态、触发方式或操作者" />}
        emptyText="暂无运行记录。"
        resource={resource}
        name="运行历史"
        headers={['状态', '触发方式', '开始时间', '结束时间', '错误', '操作者', '操作']}
        rows={data?.items ?? []}
        render={(x) => [
          statuses[x.status] || pretty(x.status),
          triggers[x.trigger] || pretty(x.trigger),
          date(x.started || x.created),
          x.finished ? date(x.finished) : null,
          x.error,
          x.actor,
          editable && can('retry') && x.status === 'failed' && (
            <RowActions name={x.id}>
              <DropdownMenuItem
                disabled={busy}
                onSelect={() => execute(() => retryJobRun(base, row.id, x.id))}
              >
                重试
              </DropdownMenuItem>
            </RowActions>
          ),
        ]}
      />
      <Pager page={page} result={data} select={setPage} busy={busy} />
    </AdminDialog>
  );
}
