// 将仪表盘、公告和在线用户视图接入工作区路由。
import { useTenantWorkspace } from '@/shared/workspace-context';
import { Announcements } from './Announcements';
import { DashboardStats } from './DashboardStats';
import { OnlineUsers } from './OnlineUsers';

export function DashboardPage() {
  const { base, liveRevision } = useTenantWorkspace();
  return <DashboardStats base={base} revision={liveRevision} />;
}

export function AnnouncementsPage() {
  const { base, liveRevision } = useTenantWorkspace();
  return <Announcements base={base} revision={liveRevision} />;
}

export function OnlinePage() {
  const { base, security, refreshSecurity } = useTenantWorkspace();
  return <OnlineUsers base={base} security={security} refreshSecurity={refreshSecurity} />;
}
