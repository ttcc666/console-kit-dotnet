// 按功能开关的加载结果呈现投递、文档与外部集成页面。
import { useTenantWorkspace, useWorkspace } from '@/shared/workspace-context';
import { DeliveryCenter } from './delivery';
import { ApiDocumentation, ExternalIntegrations } from './providers';

export function DeliveryPage() {
  const { base, nav } = useTenantWorkspace();
  return <DeliveryCenter base={base} owner={nav.owner} />;
}

export function DocumentationPage() {
  return <ApiDocumentation />;
}

export function IntegrationsPage() {
  const { base, nav, security, refreshSecurity, integrationStatus } = useWorkspace();
  return (
    <ExternalIntegrations
      base={base ?? undefined}
      security={security}
      refreshSecurity={refreshSecurity}
      owner={nav?.owner}
      resource={integrationStatus}
    />
  );
}
