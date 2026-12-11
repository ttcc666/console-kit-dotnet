// 展示组织架构树视图与图谱视图，并对外暴露数据范围文案。
import { useState } from 'react';
import { Building2, ListTree, Network, Pencil } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { FetchState, Panel } from '@/shared/admin';
import { usePageActions } from '@/shared/page-actions';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import type { RecordRow } from '@/shared/records/api';
import { normalizeTree, type MenuTreeNode } from '@/shared/tree';
import { TreeNodes } from '@/shared/TreeNodes';
import { fetchOrganizationTree } from './api';
import { useWorkspace } from '@/shared/workspace-context';

export const scopeKeys = ['all', 'own', 'department', 'subtree', 'custom', 'union'] as const;
export const scopeKeySet = new Set<string>(scopeKeys);

type EditOrgNode = (row: RecordRow) => void;

function toDepartmentRow(node: MenuTreeNode): RecordRow {
  return {
    id: node.id,
    name: node.name ?? '',
    editVersion: node.editVersion,
    data: JSON.stringify({ parent: node.parentId || '' }),
  };
}

function OrgChartNode({ node, canEdit, edit }: { node: MenuTreeNode; canEdit: boolean; edit: EditOrgNode }) {
  return (
    <div className="flex flex-col items-center">
      <div className="flex items-center gap-2 rounded-lg border bg-card px-3 py-2 text-sm shadow-xs">
        <Building2 className="size-4 shrink-0 text-primary" />
        <span className="font-medium whitespace-nowrap">{node.name}</span>
        {canEdit && (
          <Button
            type="button"
            variant="ghost"
            size="sm"
            className="h-6 px-1.5"
            onClick={(e) => {
              e.preventDefault();
              edit(toDepartmentRow(node));
            }}
          >
            <Pencil className="size-3.5" />
          </Button>
        )}
      </div>
      {node.children.length > 0 && (
        <>
          <div className="h-4 w-px bg-border" />
          <div className="relative flex flex-wrap justify-center gap-4 border-t border-border pt-4">
            {node.children.map((child) => (
              <OrgChartNode key={child.id} node={child} canEdit={canEdit} edit={edit} />
            ))}
          </div>
        </>
      )}
    </div>
  );
}

/**
 * 加载组织树并呈现节点，在可编辑时将选中部门交给编辑器处理。
 */
export function OrganizationTree({
  base,
  edit,
  revision,
}: {
  base: string;
  edit: EditOrgNode;
  revision: number;
}) {
  const { t } = useWorkspace();
  const can = usePageActions();
  const [viewMode, setViewMode] = useState<'tree' | 'chart'>('tree');
  const tenant = tenantFromBase(base);
  const resource = useGeneratedResource(
    operationPath('getOrgTree', { tenant }),
    (signal) => fetchOrganizationTree(base, signal),
    { revision },
  );
  const { roots } = normalizeTree(resource.data?.items);
  return (
    <Panel
      title={t('tenancy.organization.title')}
      description={t('tenancy.organization.description')}
      action={
        <div className="flex gap-1">
          <Button
            type="button"
            size="sm"
            variant={viewMode === 'tree' ? 'default' : 'outline'}
            onClick={() => setViewMode('tree')}
          >
            <ListTree data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.organization.tree_view')}
          </Button>
          <Button
            type="button"
            size="sm"
            variant={viewMode === 'chart' ? 'default' : 'outline'}
            onClick={() => setViewMode('chart')}
          >
            <Network data-icon="inline-start" aria-hidden="true" />
            {t('tenancy.organization.chart_view')}
          </Button>
        </div>
      }
    >
      <FetchState resource={resource} empty={!roots.length} emptyText={t('tenancy.organization.empty')}>
        {viewMode === 'chart' ? (
          <div className="overflow-x-auto py-4">
            <div className="flex min-w-max justify-center gap-8">
              {roots.map((root) => (
                <OrgChartNode key={root.id} node={root} canEdit={can('edit')} edit={edit} />
              ))}
            </div>
          </div>
        ) : (
          <TreeNodes
            items={roots}
            render={(node) => (
              <>
                <span className="inline-flex max-w-[75%] items-center gap-2 align-middle">
                  <Building2 className="size-4 shrink-0 text-muted-foreground" />
                  <span className="truncate font-medium">{node.name}</span>
                </span>
                {can('edit') && (
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    className="ms-2 align-middle"
                    onClick={(e) => {
                      e.preventDefault();
                      edit(toDepartmentRow(node));
                    }}
                  >
                    <Pencil data-icon="inline-start" aria-hidden="true" />
                    {t('tenancy.action.edit')}
                  </Button>
                )}
              </>
            )}
          />
        )}
      </FetchState>
    </Panel>
  );
}
