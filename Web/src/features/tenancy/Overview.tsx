// 汇总租户概览所需的工作区信息。
import { Inbox } from 'lucide-react';
import { Button } from '@/components/ui/button';
import type { SecurityStatus } from '@/features/auth/api';

/**
 * 展示当前租户概况与可见模块的快捷入口。
 */
export function TenantOverview({
  scope,
  pages,
  security,
  pick,
}: {
  scope: { id: string; name: string; owner: number };
  pages: readonly { componentKey?: string | null; routePath?: string | null }[];
  security: SecurityStatus;
  pick: (routePath: string) => void;
}) {
  const inbox = pages.find((page) => page.componentKey === 'inbox');
  const inboxPath = typeof inbox?.routePath === 'string' ? inbox.routePath : null;
  return (
    <header className="mb-6 flex flex-wrap items-center justify-between gap-4">
      <div className="min-w-0">
        <h1>{scope.name}</h1>
        <dl className="flex flex-wrap gap-x-4 gap-y-1 text-sm">
          {(
            [
              ['租户标识', scope.id],
              ['当前身份', scope.owner ? '所有者' : '成员'],
              ['可访问页面', pages.length],
              ['账号安全', security.verified ? '已通过 MFA' : '账号密码'],
            ] as const
          ).map(([label, value]) => (
            <div key={label} className="flex min-w-0 items-baseline gap-1.5">
              <dt className="shrink-0 text-muted-foreground">{label}</dt>
              <dd className="font-medium [overflow-wrap:anywhere]">{value}</dd>
            </div>
          ))}
        </dl>
      </div>
      {inboxPath && (
        <Button variant="outline" onClick={() => pick(inboxPath)}>
          <Inbox className="size-4" />
          查看我的通知
        </Button>
      )}
    </header>
  );
}
