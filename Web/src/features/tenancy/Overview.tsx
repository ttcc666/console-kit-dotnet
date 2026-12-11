// 汇总租户概览所需的工作区信息。
import { Inbox } from 'lucide-react';
import { Button } from '@/components/ui/button';
import type { SecurityStatus } from '@/features/auth';
import { useWorkspace } from '@/shared/workspace-context';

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
  const { t } = useWorkspace();
  const inbox = pages.find((page) => page.componentKey === 'inbox');
  const inboxPath = typeof inbox?.routePath === 'string' ? inbox.routePath : null;
  return (
    <header className="mb-6 flex flex-wrap items-center justify-between gap-4">
      <div className="min-w-0">
        <h1>{scope.name}</h1>
        <dl className="flex flex-wrap gap-x-4 gap-y-1 text-sm">
          {(
            [
              [t('tenancy.overview.tenant_id'), scope.id],
              [
                t('tenancy.overview.current_role'),
                scope.owner ? t('tenancy.role.owner') : t('tenancy.role.member'),
              ],
              [t('tenancy.overview.available_pages'), pages.length],
              [
                t('tenancy.overview.account_security'),
                security.verified ? t('tenancy.overview.mfa_verified') : t('tenancy.overview.password_auth'),
              ],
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
          <Inbox data-icon="inline-start" aria-hidden="true" />
          {t('tenancy.overview.view_inbox')}
        </Button>
      )}
    </header>
  );
}
