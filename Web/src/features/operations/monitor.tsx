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
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { Label } from '@/components/ui/label';
import { Activity, Cpu, Network, RefreshCw, Server } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Badge } from '@/components/ui/badge';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { bytes } from '@/shared/format';
import {
  fetchAccessLogs,
  fetchServerMonitor,
  fetchTenantFailures,
  type ListTenantFailuresParams,
} from './api';

const percent = (x: number | null | undefined) =>
  x == null || !Number.isFinite(x) ? '—' : x.toLocaleString(undefined, { maximumFractionDigits: 1 }) + '%';

const display = (x: string | number | null | undefined) => (x == null ? '—' : String(x));
const rate = (value: number | null | undefined) => (value == null ? '—' : bytes(value) + '/秒');
const second = (value: number | null | undefined) =>
  value == null ? '—' : value.toLocaleString(undefined, { maximumFractionDigits: 1 }) + ' 秒';
const unknown = (x: string | null | undefined) => (x == null ? '此平台未提供' : x);

/**
 * 每五秒重新读取监控快照，区分主机、进程和网络指标及不可用值。
 */
export function ServerMonitor() {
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
      title: '应用进程',
      icon: Activity,
      fields: [
        ['进程 ID', proc?.pid],
        ['运行时间', second(proc?.uptimeSeconds)],
        ['CPU', percent(proc?.cpuPercent)],
        ['工作集内存', bytes(proc?.workingSetBytes)],
        ['私有内存', bytes(proc?.privateBytes)],
        ['GC 堆', bytes(proc?.gcHeapBytes)],
        ['托管内存', bytes(proc?.managedBytes)],
        ['线程数', proc?.threadCount],
      ],
    },
    {
      title: '主机资源',
      icon: Cpu,
      fields: [
        ['逻辑核心', host?.logicalProcessors],
        ['CPU', percent(host?.cpuPercent)],
        ['总内存', bytes(host?.totalMemoryBytes)],
        ['可用内存', bytes(host?.availableMemoryBytes)],
        ['负载 1 / 5 / 15 分钟', [host?.load1m, host?.load5m, host?.load15m].map(display).join(' / ')],
      ],
    },
    {
      title: '网络流量',
      icon: Network,
      fields: [
        ['累计接收', bytes(network?.receivedBytes)],
        ['累计发送', bytes(network?.sentBytes)],
        ['接收速度', rate(network?.receiveBytesPerSecond)],
        ['发送速度', rate(network?.sendBytesPerSecond)],
      ],
    },
  ];
  const interfaces = network?.interfaces ?? [];
  return (
    <Panel
      title="服务监控"
      description="实时读取应用进程、主机和网络采样。当前平台不可取得的指标显示为 —。"
      action={
        <Button type="button" size="sm" variant="outline" onClick={resource.reload}>
          <RefreshCw />
          刷新
        </Button>
      }
    >
      <FetchState resource={resource}>
        <>
          <p className="mb-4 flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
            <Server className="size-4" />
            {unknown(data?.os)}
            {data?.machine ? ' · ' + data.machine : ''} · 采样 {timestamp(data?.sampledAt)}
            {data?.sampleSeconds != null ? ' · 窗口 ' + second(data.sampleSeconds) : ''}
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
              <h2>网络接口</h2>
              <RecordsTable
                name="网络接口"
                headers={['名称', '接收量', '发送量', '接收速度', '发送速度']}
                rows={interfaces}
                render={(row) => [
                  row.name,
                  bytes(row.receivedBytes),
                  bytes(row.sentBytes),
                  rate(row.receiveBytesPerSecond),
                  rate(row.sendBytesPerSecond),
                ]}
              />
            </div>
          )}
          {data?.scheduler && (
            <div className="mt-5 rounded-lg border border-border p-4 text-sm">
              <h2>任务调度 · {data.scheduler.engine}</h2>
              <p>
                {data.scheduler.enabled ? '已启用' : '已停用'} · 轮询间隔 {second(data.scheduler.pollSeconds)}
              </p>
              <p className="text-muted-foreground">
                开始 {timestamp(data.scheduler.lastStartedAt)} · 完成{' '}
                {timestamp(data.scheduler.lastCompletedAt)}
                {data.scheduler.lastCompletedSuccessfully == null
                  ? ''
                  : data.scheduler.lastCompletedSuccessfully
                    ? ' · 轮询成功'
                    : ' · 轮询失败'}
              </p>
            </div>
          )}
        </>
      </FetchState>
    </Panel>
  );
}

const events: Record<string, string> = {
  login: '登录',
  logout: '退出',
  'login.success': '登录成功',
  'login.failed': '登录失败',
  'auth.login': '登录',
  'auth.logout': '退出',
  'auth.failed': '登录失败',
  'auth.oidc': '单点登录',
  'auth.session_revoked': '注销指定会话',
  'auth.revoke': '注销所有会话',
  'workspace.enter': '进入租户工作空间',
  'workspace.exit': '离开租户工作空间',
  'workspace.session_revoked': '管理员强制下线',
};

/**
 * 按指定平台或租户范围分页读取访问日志，支持筛选与重新加载。
 */
export function AccessLogs({ base }: { base?: string }) {
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const path = base
    ? operationPath('listTenantAccessLog', { tenant: tenantFromBase(base) }, search.params)
    : operationPath('listPlatformAccessLog', undefined, search.params);
  const resource = useGeneratedResource(path, (signal) => fetchAccessLogs(base, search.params, signal));
  const items = resource.data?.items ?? [];
  return (
    <Panel
      title="访问日志"
      description={
        resource.data?.scope === 'tenant'
          ? '查看当前租户工作空间的进入、退出和强制下线。'
          : '查看平台级登录、退出和会话活动。'
      }
    >
      <RecordsTable
        toolbar={<PageSearch search={search} label="账户或事件" />}
        emptyText="暂无记录。"
        resource={resource}
        name="访问日志"
        headers={['时间', '账户', '事件', 'IP', 'IP 归属地']}
        rows={items}
        render={(row) => [
          timestamp(row.at),
          row.actor ?? '—',
          (row.event && events[row.event]) || row.event || '—',
          row.ip || '—',
          row.ipLocation || '—',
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
    <Panel title="故障日志" description="故障摘要经过脱敏；结合追踪编号定位服务器日志中的相关请求。">
      <form className="filter-grid" onSubmit={search}>
        <Label>
          关键词
          <Input name="q" maxLength={120} />
        </Label>
        <Label>
          分类
          <Input name="category" maxLength={40} />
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
            type="reset"
            variant="outline"
            onClick={() => {
              setPage(1);
              setFilters({});
            }}
          >
            清除
          </Button>
        </div>
      </form>
      <RecordsTable
        emptyText="暂无记录。"
        resource={resource}
        name="故障日志"
        headers={['时间', '级别', '分类 / 事件', '请求', '追踪编号']}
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
