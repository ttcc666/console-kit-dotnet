// 展示租户仪表盘统计并响应实时刷新。
import { FetchState, Panel } from '@/shared/admin';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader } from '@/components/ui/card';
import { RefreshCw } from 'lucide-react';
import { fetchDashboardStats } from './api';

export function DashboardStats({ base, revision }: { base: string; revision: number }) {
  const tenant = tenantFromBase(base);
  const resource = useGeneratedResource(
    operationPath('getDashboard', { tenant }),
    (signal) => fetchDashboardStats(base, signal),
    { revision, poll: 30000 },
  );
  const info = resource.data;
  const cards = [
    ['成员', 'members'],
    ['角色', 'roles'],
    ['在线人数', 'online'],
    ['公告', 'announcements'],
    ['我的未读', 'unread'],
  ] as const;
  const visibleCards = cards.filter(([, key]) => info?.[key] != null);
  const days = info?.days ?? [];
  const max = Math.max(1, ...days.map((row) => Number(row.operations) || 0));
  return (
    <Panel
      title={info?.title || '租户监控概览'}
      action={
        <Button type="button" variant="outline" size="sm" onClick={resource.reload}>
          <RefreshCw />
          刷新
        </Button>
      }
    >
      <FetchState resource={resource}>
        {visibleCards.length > 0 ? (
          <div className="grid grid-cols-[repeat(auto-fit,minmax(min(100%,8rem),1fr))] gap-3">
            {visibleCards.map(([label, key]) => (
              <Card key={key} className="gap-3 py-4">
                <CardHeader className="px-4">
                  <CardDescription>{label}</CardDescription>
                </CardHeader>
                <CardContent className="px-4 text-2xl font-semibold tabular-nums">
                  {Number(info?.[key]).toLocaleString()}
                </CardContent>
              </Card>
            ))}
          </div>
        ) : (
          <p className="text-sm text-muted-foreground">没有可查看的统计指标。</p>
        )}
        {days.length > 0 && (
          <div
            className="mt-6"
            role="img"
            aria-label={
              '近期操作趋势：' + days.map((row) => row.date + ' ' + row.operations + ' 次').join('；')
            }
          >
            <h2>近期操作趋势</h2>
            <div
              className="grid auto-cols-[minmax(2.1rem,1fr)] grid-flow-col gap-1 overflow-x-auto rounded-lg border border-border p-2 sm:gap-2"
              aria-hidden="true"
            >
              {days.map((row) => (
                <div className="flex min-w-0 flex-col items-center gap-1.5" key={row.date}>
                  <div className="flex h-24 w-full items-end justify-center rounded-md bg-muted/45">
                    <div
                      title={row.date + ' · ' + row.operations + ' 次'}
                      className="w-4/5 max-w-16 rounded-sm bg-primary/70"
                      style={{ height: (Number(row.operations) * 100) / max + '%' }}
                    />
                  </div>
                  <span className="text-xs font-medium tabular-nums">{row.operations}</span>
                  <span className="text-[.68rem] text-muted-foreground">{String(row.date).slice(-5)}</span>
                </div>
              ))}
            </div>
          </div>
        )}
      </FetchState>
    </Panel>
  );
}
