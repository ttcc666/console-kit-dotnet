// 展示服务器采样指标、访问日志和失败事件。
import { type FormEvent, useState } from 'react';
import {
  useTablePreferences,
  FetchState,
  Pager,
  Panel,
  RecordsTable,
  timestamp,
  PageSearch,
  usePageSearch,
} from '@/shared/admin';
import { useGeneratedResource } from '@/shared/api/query';
import { useWorkspace } from '@/shared/workspace-context';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { Label } from '@/components/ui/label';
import { Activity, Cpu, Network, RefreshCw, RotateCcw, Search, Server } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { DateTimeRangePicker } from '@/components/console-fields';
import { Input } from '@/components/ui/input';
import { Badge } from '@/components/ui/badge';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { bytes } from '@/shared/format';
import {
  fetchAccessLogs,
  fetchServerMonitor,
  fetchTenantFailures,
  formatIpLocation,
  type ListTenantFailuresParams,
} from './api';

const percent = (x: number | null | undefined, locale: string) =>
  x == null || !Number.isFinite(x)
    ? '—'
    : new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(x) + '%';

const display = (x: string | number | null | undefined) => (x == null ? '—' : String(x));
const rate = (value: number | null | undefined, locale: string, unit: string) =>
  value == null ? '—' : bytes(value, locale) + unit;
const second = (value: number | null | undefined, locale: string) =>
  value == null ? '—' : new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(value) + ' s';

/**
 * 每五秒重新读取监控快照，区分主机、进程和网络指标及不可用值。
 */
export function ServerMonitor() {
  const { t, locale } = useWorkspace();
  const lang = locale.activeLocale;
  const resource = useGeneratedResource(operationPath('getMonitor'), (signal) => fetchServerMonitor(signal), {
    poll: 5000,
  });
  const data = resource.data;
  const proc = data?.process;
  const host = data?.host;
  const network = data?.network;
  const sections: Array<{
    title: string;
    icon: typeof Activity;
    fields: Array<[string, string | number | null | undefined]>;
  }> = [
    {
      title: t('operations.monitor.process'),
      icon: Activity,
      fields: [
        [t('operations.monitor.process_id'), proc?.pid],
        [t('operations.monitor.uptime'), second(proc?.uptimeSeconds, lang)],
        ['CPU', percent(proc?.cpuPercent, lang)],
        [t('operations.monitor.working_set'), bytes(proc?.workingSetBytes, lang)],
        [t('operations.monitor.private_memory'), bytes(proc?.privateBytes, lang)],
        [t('operations.monitor.gc_heap'), bytes(proc?.gcHeapBytes, lang)],
        [t('operations.monitor.managed_memory'), bytes(proc?.managedBytes, lang)],
        [t('operations.monitor.threads'), proc?.threadCount],
      ],
    },
    {
      title: t('operations.monitor.host_resources'),
      icon: Cpu,
      fields: [
        [t('operations.monitor.logical_processors'), host?.logicalProcessors],
        ['CPU', percent(host?.cpuPercent, lang)],
        [t('operations.monitor.total_memory'), bytes(host?.totalMemoryBytes, lang)],
        [t('operations.monitor.available_memory'), bytes(host?.availableMemoryBytes, lang)],
        [t('operations.monitor.load'), [host?.load1m, host?.load5m, host?.load15m].map(display).join(' / ')],
      ],
    },
    {
      title: t('operations.monitor.network_traffic'),
      icon: Network,
      fields: [
        [t('operations.monitor.received_total'), bytes(network?.receivedBytes, lang)],
        [t('operations.monitor.sent_total'), bytes(network?.sentBytes, lang)],
        [
          t('operations.monitor.receive_rate'),
          rate(network?.receiveBytesPerSecond, lang, t('operations.monitor.per_second')),
        ],
        [
          t('operations.monitor.send_rate'),
          rate(network?.sendBytesPerSecond, lang, t('operations.monitor.per_second')),
        ],
      ],
    },
  ];
  const interfaces = network?.interfaces ?? [];
  return (
    <Panel
      title={t('operations.monitor.title')}
      description={t('operations.monitor.description')}
      action={
        <Button type="button" size="sm" variant="outline" onClick={resource.reload}>
          <RefreshCw data-icon="inline-start" aria-hidden="true" />
          {t('operations.refresh')}
        </Button>
      }
    >
      <FetchState resource={resource}>
        <>
          <p className="mb-4 flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
            <Server className="size-4" />
            {data?.os ?? t('operations.platform_unavailable')}
            {data?.machine ? ' · ' + data.machine : ''} · {t('operations.monitor.sampled')}{' '}
            {timestamp(data?.sampledAt)}
            {data?.sampleSeconds != null
              ? ' · ' + t('operations.monitor.window') + ' ' + second(data.sampleSeconds, lang)
              : ''}
          </p>
          <div className="grid gap-4 lg:grid-cols-3">
            {sections.map(({ title, icon: Icon, fields }) => (
              <Card key={title} className="gap-3">
                <CardHeader>
                  <CardTitle className="flex items-center gap-2">
                    <Icon className="size-4" />
                    {title}
                  </CardTitle>
                </CardHeader>
                <CardContent>
                  <dl className="space-y-2 text-sm">
                    {fields.map(([name, value]) => (
                      <div key={name} className="flex flex-wrap justify-between gap-x-2">
                        <dt className="text-muted-foreground">{name}</dt>
                        <dd className="tabular-nums">{display(value)}</dd>
                      </div>
                    ))}
                  </dl>
                </CardContent>
              </Card>
            ))}
          </div>
          {interfaces.length > 0 && (
            <div className="mt-5">
              <h2>{t('operations.monitor.interfaces')}</h2>
              <RecordsTable
                name={t('operations.monitor.interfaces')}
                headers={[
                  t('operations.name'),
                  t('operations.monitor.received_total'),
                  t('operations.monitor.sent_total'),
                  t('operations.monitor.receive_rate'),
                  t('operations.monitor.send_rate'),
                ]}
                rows={interfaces}
                render={(row) => [
                  row.name,
                  bytes(row.receivedBytes, lang),
                  bytes(row.sentBytes, lang),
                  rate(row.receiveBytesPerSecond, lang, t('operations.monitor.per_second')),
                  rate(row.sendBytesPerSecond, lang, t('operations.monitor.per_second')),
                ]}
              />
            </div>
          )}
          {data?.scheduler && (
            <div className="mt-5 rounded-lg border border-border p-4 text-sm">
              <h2>
                {t('operations.monitor.scheduler')} · {data.scheduler.engine}
              </h2>
              <p>
                {data.scheduler.enabled ? t('operations.enabled') : t('operations.disabled')} ·{' '}
                {t('operations.monitor.poll_interval')} {second(data.scheduler.pollSeconds, lang)}
              </p>
              <p className="text-muted-foreground">
                {t('operations.monitor.started')} {timestamp(data.scheduler.lastStartedAt)} ·{' '}
                {t('operations.monitor.completed')} {timestamp(data.scheduler.lastCompletedAt)}
                {data.scheduler.lastCompletedSuccessfully == null
                  ? ''
                  : data.scheduler.lastCompletedSuccessfully
                    ? ' · ' + t('operations.monitor.poll_succeeded')
                    : ' · ' + t('operations.monitor.poll_failed')}
              </p>
            </div>
          )}
        </>
      </FetchState>
    </Panel>
  );
}

const eventKeys: Record<string, string> = {
  login: 'operations.event.login',
  logout: 'operations.event.logout',
  'login.success': 'operations.event.login_success',
  'login.failed': 'operations.event.login_failed',
  'auth.login': 'operations.event.login',
  'auth.logout': 'operations.event.logout',
  'auth.failed': 'operations.event.login_failed',
  'auth.oidc': 'operations.event.oidc',
  'auth.session_revoked': 'operations.event.session_revoked',
  'auth.revoke': 'operations.event.sessions_revoked',
  'workspace.enter': 'operations.event.workspace_enter',
  'workspace.exit': 'operations.event.workspace_exit',
  'workspace.session_revoked': 'operations.event.forced_signout',
};

/**
 * 按指定平台或租户范围分页读取访问日志，支持筛选与重新加载。
 */
export function AccessLogs({ base }: { base?: string }) {
  const { t } = useWorkspace();
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const path = base
    ? operationPath('listTenantAccessLog', { tenant: tenantFromBase(base) }, search.params)
    : operationPath('listPlatformAccessLog', undefined, search.params);
  const resource = useGeneratedResource(path, (signal) => fetchAccessLogs(base, search.params, signal));
  const items = resource.data?.items ?? [];
  return (
    <Panel
      title={t('operations.access.title')}
      description={
        resource.data?.scope === 'tenant'
          ? t('operations.access.tenant_description')
          : t('operations.access.platform_description')
      }
    >
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('operations.access.search')} />}
        emptyText={t('operations.no_records')}
        resource={resource}
        name={t('operations.access.title')}
        headers={[
          t('operations.time'),
          t('operations.account'),
          t('operations.event'),
          'IP',
          t('operations.ip_location'),
        ]}
        rows={items}
        render={(row) => [
          timestamp(row.at),
          row.actor ?? '—',
          row.event && eventKeys[row.event] ? t(eventKeys[row.event]) : row.event || '—',
          row.ip || '—',
          formatIpLocation(row.ipLocation, t),
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}

/**
 * 筛选并分页展示租户失败事件，支持按时间范围查询。
 */
export function FailureLogs({ base }: { base: string }) {
  const { t } = useWorkspace();
  const [page, setPage] = useState(1);
  const [filters, setFilters] = useState<Omit<ListTenantFailuresParams, 'page' | 'pageSize'>>({});
  const { pageSize } = useTablePreferences();
  const tenant = tenantFromBase(base);
  const params: ListTenantFailuresParams = { page, pageSize, ...filters };

  const resource = useGeneratedResource(operationPath('listTenantFailures', { tenant }, params), (signal) =>
    fetchTenantFailures(base, params, signal),
  );
  const items = resource.data?.items ?? [];

  function search(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const data = new FormData(e.currentTarget);
    const next: Omit<ListTenantFailuresParams, 'page' | 'pageSize'> = {};
    const fromVal = data.get('from');
    const toVal = data.get('to');
    if (fromVal) {
      const n = Date.parse(String(fromVal));
      if (Number.isFinite(n)) next.from = Math.floor(n / 1000);
    }
    if (toVal) {
      const n = Date.parse(String(toVal));
      if (Number.isFinite(n)) next.to = Math.floor(n / 1000);
    }
    const category = String(data.get('category') || '').trim();
    if (category) next.category = category;
    const q = String(data.get('q') || '').trim();
    if (q) next.q = q;
    setFilters(next);
    setPage(1);
  }

  return (
    <Panel title={t('operations.failures.title')} description={t('operations.failures.description')}>
      <form className="filter-grid" onSubmit={search}>
        <Label>
          {t('operations.keyword')}
          <Input name="q" maxLength={120} />
        </Label>
        <Label>
          {t('operations.category')}
          <Input name="category" maxLength={40} />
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
            type="reset"
            variant="outline"
            onClick={() => {
              setPage(1);
              setFilters({});
            }}
          >
            <RotateCcw data-icon="inline-start" aria-hidden="true" />
            {t('operations.clear')}
          </Button>
        </div>
      </form>
      <RecordsTable
        emptyText={t('operations.no_records')}
        resource={resource}
        name={t('operations.failures.title')}
        headers={[
          t('operations.time'),
          t('operations.level'),
          t('operations.category_event'),
          t('operations.request'),
          t('operations.trace_id'),
        ]}
        rows={items}
        render={(row) => [
          timestamp(row.at),
          <Badge variant={row.level === 'Error' ? 'destructive' : 'secondary'}>{row.level}</Badge>,
          <span>
            {row.category}
            {row.event ? ' · ' + row.event : ''}
          </span>,
          <span>
            {row.status || '—'}
            {row.path ? ' · ' + row.path : ''}
          </span>,
          row.traceId ? <code>{row.traceId}</code> : '—',
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}
