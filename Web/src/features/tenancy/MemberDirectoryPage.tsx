// 展示租户受限成员目录和平台用户全局目录。
import { RotateCcw, Search } from 'lucide-react';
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
import { scopeKeySet } from './OrganizationTree';
import { useWorkspace } from '@/shared/workspace-context';

/**
 * 按部门和关键字搜索租户可见的成员，并分页呈现结果。
 */
export function Directory({ base }: { base: string }) {
  const { t } = useWorkspace();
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
    <Panel title={t('tenancy.directory.title')} description={t('tenancy.directory.description')}>
      <form className="filter-grid" onSubmit={search}>
        <Label>
          {t('tenancy.directory.search_email')}
          <Input name="q" maxLength={120} />
        </Label>
        {departments.length > 0 && (
          <Label>
            {t('tenancy.field.department')}
            <FieldSelect name="department">
              <FieldOption value="">{t('tenancy.directory.all_visible_departments')}</FieldOption>
              {departments.map((item) => (
                <FieldOption key={item.id} value={item.id}>
                  {item.name}
                </FieldOption>
              ))}
            </FieldSelect>
          </Label>
        )}
        <div className="actions">
          <Button>
            <Search data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.action.filter')}
          </Button>
          <Button
            type="reset"
            variant="outline"
            onClick={() => {
              setFilters({});
              setPage(1);
            }}
          >
            <RotateCcw data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.action.clear')}
          </Button>
        </div>
      </form>
      {resource.data?.scope && (
        <p className="my-2 text-sm text-muted-foreground">
          {t('tenancy.directory.current_scope')}
          {scopeKeySet.has(resource.data.scope)
            ? t(`tenancy.scope.${resource.data.scope}`)
            : resource.data.scope}
        </p>
      )}
      <RecordsTable
        emptyText={t('tenancy.empty.records')}
        resource={resource}
        name={t('tenancy.directory.title')}
        headers={[t('tenancy.field.member'), t('tenancy.field.email'), t('tenancy.field.department')]}
        rows={items}
        render={(row) => [
          row.name,
          row.email,
          row.departmentName || t('tenancy.directory.unassigned_department'),
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}

/**
 * 分页读取平台用户信息并呈现搜索结果。
 */
export function PlatformUsers() {
  const { t } = useWorkspace();
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const resource = useGeneratedResource(
    operationPath('listPlatformUsers', undefined, search.params),
    (signal) => fetchPlatformUsers(search.params, signal),
  );
  const items = resource.data?.items ?? [];
  return (
    <Panel title={t('tenancy.platform_users.title')} description={t('tenancy.platform_users.description')}>
      <RecordsTable
        toolbar={<PageSearch search={search} label={t('tenancy.field.email')} />}
        emptyText={t('tenancy.empty.records')}
        resource={resource}
        name={t('tenancy.platform_users.name')}
        headers={[
          t('tenancy.field.email'),
          t('tenancy.platform_users.tenant_count'),
          t('tenancy.platform_users.platform_role'),
        ]}
        rows={items}
        render={(row) => [
          row.email,
          row.tenantCount,
          row.isPlatformAdmin
            ? t('tenancy.role.platform_admin')
            : t('tenancy.platform_users.regular_account'),
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} />}
    </Panel>
  );
}
