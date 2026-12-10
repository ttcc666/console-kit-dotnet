// 将运营监控和日志页面接入租户及平台工作区。
import { useTenantWorkspace } from '@/shared/workspace-context';
import { AuditExplorer } from './audit-jobs';
import { AccessLogs, FailureLogs, ServerMonitor } from './monitor';
export { JobsPage, InboxPage } from './records';

export function AuditPage() {
  const { base } = useTenantWorkspace();
  return <AuditExplorer base={base} />;
}

export function AccessPage() {
  const { base } = useTenantWorkspace();
  return <AccessLogs base={base} />;
}

export function FailuresPage() {
  const { base } = useTenantWorkspace();
  return <FailureLogs base={base} />;
}

export function MonitorPage() {
  return <ServerMonitor />;
}

export function PlatformAccessPage() {
  return <AccessLogs />;
}
