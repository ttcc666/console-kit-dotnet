// 按资源展示权限目录，供管理员理解可以授予的操作。
import { Eye, KeyRound, Shield } from 'lucide-react';
import { useState } from 'react';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { RowActions, AdminDialog, Details, FetchState, Panel, RecordsTable } from '@/shared/admin';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { Button } from '@/components/ui/button';
import type { ResponsePermissionInventoryEndpointsItem } from '@/generated/model';
import { fetchPermissionCatalog } from './api';
import { useWorkspace } from '@/shared/workspace-context';

const riskKeys: Record<string, string> = {
  anonymous: 'anonymous',
  cookie: 'cookie',
  'tenant-member': 'tenant_member',
  'tenant-permission': 'tenant_permission',
  'tenant-owner': 'tenant_owner',
  'platform-admin': 'platform_admin',
  'provider-signed': 'provider_signed',
  'manual-or-dynamic': 'manual_dynamic',
  unclassified: 'unclassified',
};

/**
 * 按模块查看可授予权限，呈现当前选中模块或操作的说明。
 */
export function PermissionCatalog({ base }: { base: string }) {
  const { t } = useWorkspace();
  const tenant = tenantFromBase(base);
  const resource = useGeneratedResource(operationPath('getPermissionCatalog', { tenant }), (signal) =>
    fetchPermissionCatalog(base, signal),
  );
  const data = resource.data;
  const [selected, setSelected] = useState<ResponsePermissionInventoryEndpointsItem | null>(null);
  const [mode, setMode] = useState<'permissions' | 'endpoints'>('permissions');
  const riskLabel = (security: string) =>
    riskKeys[security] ? t(`tenancy.security.${riskKeys[security]}`) : security;

  return (
    <Panel title={t('tenancy.permissions.title')} description={t('tenancy.permissions.description')}>
      <div className="actions mb-3">
        <Button
          type="button"
          aria-pressed={mode === 'permissions'}
          variant={mode === 'permissions' ? 'default' : 'outline'}
          onClick={() => setMode('permissions')}
        >
          <KeyRound data-icon="inline-start" aria-hidden="true" />
          {t('tenancy.permissions.permission_keys')}
        </Button>
        <Button
          type="button"
          aria-pressed={mode === 'endpoints'}
          variant={mode === 'endpoints' ? 'default' : 'outline'}
          onClick={() => setMode('endpoints')}
        >
          <Shield data-icon="inline-start" aria-hidden="true" />
          {t('tenancy.permissions.endpoint_authorization')}
        </Button>
      </div>
      {selected && (
        <AdminDialog title={t('tenancy.permissions.view_endpoint')} onClose={() => setSelected(null)}>
          <Details
            items={[
              [t('tenancy.permissions.method'), selected.method],
              [t('tenancy.permissions.route'), selected.route],
              [t('tenancy.permissions.resource'), selected.resource],
              [t('tenancy.permissions.permission_keys'), selected.permissions.join('、')],
              [t('tenancy.permissions.authorization'), riskLabel(selected.security)],
              [t('tenancy.permissions.classification'), selected.classification],
            ]}
          />
        </AdminDialog>
      )}
      <FetchState resource={resource}>
        {mode === 'permissions' ? (
          <RecordsTable
            key="permissions"
            name={t('tenancy.permissions.permission_keys')}
            headers={[
              t('tenancy.field.key'),
              t('tenancy.field.description'),
              t('tenancy.field.module'),
              t('tenancy.field.actions'),
            ]}
            rows={data?.permissions ?? []}
            searchable={(item) => [item.key, item.label, item.module]}
            render={(item) => [item.key, item.label, item.module, item.action]}
          />
        ) : (
          <>
            <p className="my-2 text-sm text-muted-foreground">
              {t('tenancy.permissions.unclassified_endpoints')}
              {data?.unclassifiedCount ?? 0}
            </p>
            <RecordsTable
              key="endpoints"
              name={t('tenancy.permissions.endpoint_authorization')}
              headers={[
                t('tenancy.permissions.method'),
                t('tenancy.permissions.route'),
                t('tenancy.permissions.authorization'),
                t('tenancy.field.actions'),
              ]}
              rows={data?.endpoints ?? []}
              searchable={(item) => [item.method, item.route, item.resource, item.security]}
              render={(item) => [
                item.method,
                item.route,
                riskLabel(item.security),
                <RowActions name={item.route}>
                  <DropdownMenuItem onSelect={() => setSelected(item)}>
                    <Eye aria-hidden="true" />
                    {t('tenancy.action.view')}
                  </DropdownMenuItem>
                </RowActions>,
              ]}
            />
          </>
        )}
      </FetchState>
    </Panel>
  );
}
