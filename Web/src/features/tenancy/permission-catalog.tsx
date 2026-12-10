// 按资源展示权限目录，供管理员理解可以授予的操作。
import { useState } from 'react';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { RowActions, AdminDialog, Details, FetchState, Panel, RecordsTable } from '@/shared/admin';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { Button } from '@/components/ui/button';
import type { ResponsePermissionInventoryEndpointsItem } from '@/generated/model';
import { fetchPermissionCatalog } from './api';

const riskLabels: Record<string, string> = {
  anonymous: '匿名',
  cookie: '登录会话',
  'tenant-member': '租户成员',
  'tenant-permission': '租户权限',
  'tenant-owner': '租户所有者',
  'platform-admin': '平台管理员',
  'provider-signed': '服务商签名',
  'manual-or-dynamic': '动态检查',
  unclassified: '待分类',
};

/**
 * 按模块查看可授予权限，呈现当前选中模块或操作的说明。
 */
export function PermissionCatalog({ base }: { base: string }) {
  const tenant = tenantFromBase(base);
  const resource = useGeneratedResource(operationPath('getPermissionCatalog', { tenant }), (signal) =>
    fetchPermissionCatalog(base, signal),
  );
  const data = resource.data;
  const [selected, setSelected] = useState<ResponsePermissionInventoryEndpointsItem | null>(null);
  const [mode, setMode] = useState<'permissions' | 'endpoints'>('permissions');

  return (
    <Panel title="权限目录" description="查看权限键和真实接口授权。未分类和动态授权不代表接口已经开放。">
      <div className="actions mb-3">
        <Button
          type="button"
          aria-pressed={mode === 'permissions'}
          variant={mode === 'permissions' ? 'default' : 'outline'}
          onClick={() => setMode('permissions')}
        >
          权限键
        </Button>
        <Button
          type="button"
          aria-pressed={mode === 'endpoints'}
          variant={mode === 'endpoints' ? 'default' : 'outline'}
          onClick={() => setMode('endpoints')}
        >
          接口授权
        </Button>
      </div>
      {selected && (
        <AdminDialog title="查看接口授权" onClose={() => setSelected(null)}>
          <Details
            items={[
              ['请求方法', selected.method],
              ['路径模板', selected.route],
              ['资源', selected.resource],
              ['权限键', selected.permissions.join('、')],
              ['授权方式', riskLabels[selected.security] || selected.security],
              ['标注来源', selected.classification],
            ]}
          />
        </AdminDialog>
      )}
      <FetchState resource={resource}>
        {mode === 'permissions' ? (
          <RecordsTable
            key="permissions"
            name="权限键"
            headers={['键', '说明', '模块', '操作']}
            rows={data?.permissions ?? []}
            searchable={(item) => [item.key, item.label, item.module]}
            render={(item) => [item.key, item.label, item.module, item.action]}
          />
        ) : (
          <>
            <p className="my-2 text-sm text-muted-foreground">未分类接口：{data?.unclassifiedCount ?? 0}</p>
            <RecordsTable
              key="endpoints"
              name="接口授权"
              headers={['方法', '路径模板', '授权方式', '操作']}
              rows={data?.endpoints ?? []}
              searchable={(item) => [item.method, item.route, item.resource, item.security]}
              render={(item) => [
                item.method,
                item.route,
                riskLabels[item.security] || item.security,
                <RowActions name={item.route}>
                  <DropdownMenuItem onSelect={() => setSelected(item)}>查看</DropdownMenuItem>
                </RowActions>,
              ]}
            />
          </>
        )}
      </FetchState>
    </Panel>
  );
}
