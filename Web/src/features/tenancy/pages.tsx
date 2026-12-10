// 将组织目录、权限、平台用户及生命周期页面映射到功能入口。
import { useTenantWorkspace, useWorkspace } from '@/shared/workspace-context';
import { Directory, PlatformUsers } from './MemberDirectoryPage';
import { Positions } from './PositionsPage';
import { PermissionCatalog } from './permission-catalog';
import { TenantLifecyclePanel } from './lifecycle';
export { MembersPage, RolesPage, DepartmentsPage } from './records';

export function PositionsPage() {
  const { base } = useTenantWorkspace();
  return <Positions base={base} />;
}

export function DirectoryPage() {
  const { base } = useTenantWorkspace();
  return <Directory base={base} />;
}

export function PermissionsPage() {
  const { base } = useTenantWorkspace();
  return <PermissionCatalog base={base} />;
}

export function PlatformUsersPage() {
  return <PlatformUsers />;
}

export function LifecyclePage() {
  const { security, refreshSecurity, goHome } = useWorkspace();
  return <TenantLifecyclePanel status={security} refresh={refreshSecurity} onClose={goHome} />;
}
