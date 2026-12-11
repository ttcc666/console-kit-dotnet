// 查看审计记录及定时任务的执行历史。
import { Eye, FileDown, Play, RefreshCw, RotateCcw, Search } from 'lucide-react';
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
import {
  DateTimeRangePicker,
  FieldSelect,
  FieldOption,
  ErrorAlert,
  StatusAlert,
} from '@/components/console-fields';
import { usePageActions } from '@/shared/page-actions';
import { type Translator, useTenantWorkspace } from '@/shared/workspace-context';
import { Button } from '@/components/ui/button';
import {
  type AuditChange,
  type AuditLogItem,
  exportAuditCsv,
  fetchAuditEvents,
  fetchJobRuns,
  formatIpLocation,
  type ListAuditEventsParams,
  retryJobRun,
  triggerJobRun,
} from './api';

const date = (v: number | null | undefined) =>
  v
    ? new Intl.DateTimeFormat(document.documentElement.lang || 'zh-CN', {
        dateStyle: 'short',
        timeStyle: 'short',
      }).format(new Date(v * 1000))
    : '—';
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
const statusText = (value: string, t: Translator) => {
  const labels: Record<string, string> = {
    queued: 'operations.job_status.queued',
    running: 'operations.job_status.running',
    succeeded: 'operations.job_status.succeeded',
    failed: 'operations.job_status.failed',
    cancelled: 'operations.job_status.cancelled',
    skipped: 'operations.job_status.skipped',
  };
  const key = labels[value];
  return key ? t(key) : value;
};
const triggerText = (value: string, t: Translator) => {
  const labels: Record<string, string> = {
    scheduled: 'operations.trigger.scheduled',
    manual: 'operations.trigger.manual',
    retry: 'operations.trigger.retry',
  };
  const key = labels[value];
  return key ? t(key) : value;
};

/**
 * 分页查看租户审计事件，按操作、时间和结果筛选，并使用相同条件导出 CSV。
 */
export function AuditExplorer({ base }: { base: string }) {
  const { t } = useTenantWorkspace();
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
      setError(t('operations.start_after_end'));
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

  const outcomeText = (value: string) =>
    value === 'failure' ? t('operations.failed') : t('operations.recorded');
  return (
    <Panel
      title={t('operations.audit.title')}
      description={t('operations.audit.description')}
      action={
        can('export') && (
          <Button type="button" variant="outline" disabled={exportBusy || !data} onClick={exportCsv}>
            <FileDown data-icon="inline-start" aria-hidden="true" />
            {t('operations.export_filtered')}
          </Button>
        )
      }
    >
      <form onSubmit={query} className="filter-grid">
        <Label>
          {t('operations.keyword')}
          <Input name="q" type="search" maxLength={120} />
        </Label>
        <Label>
          {t('operations.actor')}
          <Input name="actor" maxLength={120} placeholder={t('operations.email_or_text')} />
        </Label>
        <Label>
          {t('operations.action')}
          <Input name="action" maxLength={120} placeholder={t('operations.action_example')} />
        </Label>
        <Label>
          {t('operations.module')}
          <Input name="module" maxLength={60} placeholder={t('operations.module_example')} />
        </Label>
        <Label>
          {t('operations.result')}
          <FieldSelect name="outcome">
            <FieldOption value="">{t('operations.all_results')}</FieldOption>
            <FieldOption value="recorded">{t('operations.recorded')}</FieldOption>
            <FieldOption value="failure">{t('operations.failed')}</FieldOption>
          </FieldSelect>
        </Label>
        <Label className="sm:col-span-2">
          {t('operations.time_range')}
          <DateTimeRangePicker fromName="from" toName="to" />
        </Label>
        <div className="actions">
          <Button>
            <Search data-icon="inline-start" aria-hidden="true" />
            {t('operations.filter')}
          </Button>
          <Button
            variant="outline"
            type="reset"
            onClick={() => {
              setPage(1);
              setFilters({});
              setError('');
            }}
          >
            <RotateCcw data-icon="inline-start" aria-hidden="true" />
            {t('operations.clear')}
          </Button>
        </div>
      </form>
      <LoadError error={error} />
      {selected && (
        <AdminDialog title={t('operations.audit.details')} wide onClose={() => setSelected(null)}>
          <Details
            items={[
              [t('operations.action'), selected.name ?? selected.action],
              [t('operations.time'), date(selected.at)],
              [t('operations.actor'), selected.actor],
              [t('operations.target'), selected.target],
              [t('operations.module'), selected.module],
              [t('operations.result'), outcomeText(selected.outcome)],
              ['IP', selected.ip || '—'],
              [t('operations.ip_location'), formatIpLocation(selected.ipLocation, t)],
            ]}
          />
          {selected.changes.length ? (
            <div className="mt-4">
              <RecordsTable
                name={t('operations.field_changes')}
                headers={[t('operations.field'), t('operations.before'), t('operations.after')]}
                rows={selected.changes}
                render={(row: AuditChange) => [row.field, readJSON(row.before), readJSON(row.after)]}
              />
            </div>
          ) : (
            <p className="mt-4 text-sm text-muted-foreground">{t('operations.no_structured_changes')}</p>
          )}
        </AdminDialog>
      )}
      <RecordsTable
        resource={resource}
        name={t('operations.audit.records')}
        headers={[
          t('operations.time'),
          t('operations.action'),
          t('operations.actor'),
          t('operations.ip_location'),
          t('operations.result'),
          t('operations.action_details'),
        ]}
        rows={data?.items ?? []}
        render={(x) => [
          date(x.at),
          x.name ?? x.action,
          x.actor,
          x.ipLocation ? `${x.ip || ''} (${formatIpLocation(x.ipLocation, t)})` : x.ip || '—',
          outcomeText(x.outcome),
          <RowActions name={x.name}>
            <DropdownMenuItem onSelect={() => setSelected(x)}>
              <Eye aria-hidden="true" />
              {t('operations.view')}
            </DropdownMenuItem>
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
  const { t } = useTenantWorkspace();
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
      setInfo(t('operations.submitted'));
      resource.reload();
      changed?.();
    } catch (e: unknown) {
      setError(asError(e).message);
    } finally {
      setBusy(false);
    }
  }

  return (
    <AdminDialog
      title={t('operations.run_history_title', { name: row.name })}
      wide
      busy={busy}
      onClose={onClose}
    >
      <div className="row">
        {editable && can('run') && (
          <Button disabled={busy} onClick={() => execute(() => triggerJobRun(base, row.id))}>
            <Play data-icon="inline-start" aria-hidden="true" />
            {t('operations.run_now')}
          </Button>
        )}
      </div>
      <LoadError error={error} />
      {info && <StatusAlert>{info}</StatusAlert>}
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('operations.search_runs')} />}
        emptyText={t('operations.no_runs')}
        resource={resource}
        name={t('operations.run_history')}
        headers={[
          t('operations.status'),
          t('operations.trigger'),
          t('operations.start_time'),
          t('operations.end_time'),
          t('operations.error'),
          t('operations.actor'),
          t('operations.actions'),
        ]}
        rows={data?.items ?? []}
        render={(x) => [
          statusText(x.status, t),
          triggerText(x.trigger, t),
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
                <RefreshCw aria-hidden="true" />
                {t('operations.retry')}
              </DropdownMenuItem>
            </RowActions>
          ),
        ]}
      />
      <Pager page={page} result={data} select={setPage} busy={busy} />
    </AdminDialog>
  );
}
