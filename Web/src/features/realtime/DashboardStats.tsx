// 展示租户仪表盘统计并响应实时刷新。
import { FetchState, Panel } from '@/shared/admin';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader } from '@/components/ui/card';
import { Mail, Megaphone, RefreshCw, Shield, Users, Wifi } from 'lucide-react';
import { fetchDashboardStats } from './api';
import { useTenantWorkspace } from '@/shared/workspace-context';

export function DashboardStats({ base, revision }: { base: string; revision: number }) {
  const { t, locale } = useTenantWorkspace();
  const tenant = tenantFromBase(base);
  const resource = useGeneratedResource(
    operationPath('getDashboard', { tenant }),
    (signal) => fetchDashboardStats(base, signal),
    { revision, poll: 30000 },
  );
  const info = resource.data;
  const cards = [
    [t('realtime.members'), 'members', Users],
    [t('realtime.roles'), 'roles', Shield],
    [t('realtime.online'), 'online', Wifi],
    [t('realtime.announcements'), 'announcements', Megaphone],
    [t('realtime.unread'), 'unread', Mail],
  ] as const;
  const visibleCards = cards.filter(([, key]) => info?.[key] != null);
  const days = info?.days ?? [];
  const max = Math.max(1, ...days.map((row) => Number(row.operations) || 0));
  return (
    <Panel
      title={info?.title || t('realtime.dashboard.title')}
      action={
        <Button type="button" variant="outline" size="sm" onClick={resource.reload}>
          <RefreshCw data-icon="inline-start" aria-hidden="true" />
          {t('realtime.refresh')}
        </Button>
      }
    >
      <FetchState resource={resource}>
        {visibleCards.length > 0 ? (
          <div className="grid grid-cols-[repeat(auto-fit,minmax(min(100%,8rem),1fr))] gap-3">
            {visibleCards.map(([label, key, Icon]) => (
              <Card key={key} className="gap-3 py-4">
                <CardHeader className="px-4">
                  <CardDescription className="flex items-center gap-1.5">
                    <Icon className="size-3.5 shrink-0" aria-hidden="true" />
                    {label}
                  </CardDescription>
                </CardHeader>
                <CardContent className="px-4 text-2xl font-semibold tabular-nums">
                  {new Intl.NumberFormat(locale.activeLocale).format(Number(info?.[key]))}
                </CardContent>
              </Card>
            ))}
          </div>
        ) : (
          <p className="text-sm text-muted-foreground">{t('realtime.no_metrics')}</p>
        )}
        {days.length > 0 && (
          <div
            className="mt-6"
            role="img"
            aria-label={t('realtime.activity_trend_aria', {
              items: days
                .map((row) => row.date + ' ' + row.operations + ' ' + t('realtime.operations_unit'))
                .join('；'),
            })}
          >
            <h2>{t('realtime.activity_trend')}</h2>
            <div
              className="grid auto-cols-[minmax(2.1rem,1fr)] grid-flow-col gap-1 overflow-x-auto rounded-lg border border-border p-2 sm:gap-2"
              aria-hidden="true"
            >
              {days.map((row) => (
                <div className="flex min-w-0 flex-col items-center gap-1.5" key={row.date}>
                  <div className="flex h-24 w-full items-end justify-center rounded-md bg-muted/45">
                    <div
                      title={t('realtime.activity_bar_title', {
                        date: row.date,
                        count: row.operations,
                      })}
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
