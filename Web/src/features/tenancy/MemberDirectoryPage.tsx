// 展示租户受限成员目录和平台用户全局目录。
import { type FormEvent, useState } from 'react';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';
import { FieldSelect, FieldOption } from '@/components/console-fields';
import { useTablePreferences, Pager, Panel, RecordsTable, PageSearch, usePageSearch } from '@/shared/admin';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { normalizeTree } from '@/shared/tree';
import { fetchDirectoryMembers, fetchOrganizationTree, fetchPlatformUsers } from './api';
import { scopeLabels } from './OrganizationTree';

/**
 * 按部门和关键字搜索租户可见的成员，并分页呈现结果。
 */
export function Directory({ base }: { base: string }) {
  const [page, setPage] = useState(1);
  const [filters, setFilters] = useState<{ q?: string; department?: string }>({});
  const tenant = tenantFromBase(base);
  const org = useGeneratedResource(operationPath('getOrgTree', { tenant }), (signal) =>
    fetchOrganizationTree(base, signal),
  );
  const { pageSize } = useTablePreferences();
  const params = { page, pageSize, ...filters };
  const resource = useGeneratedResource(operationPath('listDirectoryMembers', { tenant }, params), (signal) =>
    fetchDirectoryMembers(base, params, signal),
  );
  const items = resource.data?.items ?? [];
  const { rows: departments } = normalizeTree(org.data?.items);

  function search(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const data = new FormData(e.currentTarget);
    const q = String(data.get('q') ?? '').trim();
    const department = String(data.get('department') ?? '');
    setFilters({
      ...(q ? { q } : {}),
      ...(department ? { department } : {}),
    });
    setPage(1);
  }

  return (
    <Panel title="成员目录" description="仅显示你的角色数据范围允许访问的启用成员。">
      <form className="filter-grid" onSubmit={search}>
        <Label>
          搜索成员邮箱
          <Input name="q" maxLength={120} />
        </Label>
        {departments.length > 0 && (
          <Label>
            部门
            <FieldSelect name="department">
              <FieldOption value="">所有可见部门</FieldOption>
              {departments.map((item) => (
                <FieldOption key={item.id} value={item.id}>
                  {item.name}
                </FieldOption>
              ))}
            </FieldSelect>
          </Label>
        )}
        <div className="actions">
          <Button>筛选</Button>
          <Button
            type="reset"
            variant="outline"
            onClick={() => {
              setFilters({});
              setPage(1);
            }}
          >
            清除
          </Button>
        </div>
      </form>
      {resource.data?.scope && (
        <p className="my-2 text-sm text-muted-foreground">
          当前范围：{scopeLabels[resource.data.scope] || resource.data.scope}
        </p>
      )}
      <RecordsTable
        emptyText="暂无记录。"
        resource={resource}
        name="成员目录"
        headers={['成员', '邮箱', '部门']}
        rows={items}
        render={(row) => [row.name, row.email, row.departmentName || '未分配部门']}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}

/**
 * 分页读取平台用户信息并呈现搜索结果。
 */
export function PlatformUsers() {
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const resource = useGeneratedResource(
    operationPath('listPlatformUsers', undefined, search.params),
    (signal) => fetchPlatformUsers(search.params, signal),
  );
  const items = resource.data?.items ?? [];
  return (
    <Panel title="平台用户目录" description="跨租户查看账户摘要；不会授予登录或操作他人租户的权限。">
      <RecordsTable
        toolbar={<PageSearch search={search} label="邮箱" />}
        emptyText="暂无记录。"
        resource={resource}
        name="平台用户"
        headers={['邮箱', '租户数', '平台权限']}
        rows={items}
        render={(row) => [row.email, row.tenantCount, row.isPlatformAdmin ? '平台管理员' : '普通账户']}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}
