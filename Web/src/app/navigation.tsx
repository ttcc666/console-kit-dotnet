import type { NavItem } from '@/components/layout/types';
import { normalizeTree, type MenuTreeNode } from '@/shared/tree';
import { Folder, Settings } from 'lucide-react';
import { menuIcons } from '@/shared/menu-icons';
import { platformRoutes, tenantRoutes } from './routes';

export function menuNavigation(
  items: unknown,
  select: (path: string, key: string) => void,
  show: (key: string) => boolean,
  title: (node: MenuTreeNode) => string,
  platform: boolean,
): NavItem[] {
  function links(rows: MenuTreeNode[]): NavItem[] {
    return rows.flatMap<NavItem>((row) => {
      const iconKey = typeof row.icon === 'string' ? row.icon : '';
      const icon = iconKey ? menuIcons[iconKey] : undefined;
      if (row.kind === 'directory') {
        const children = links(row.children);
        return children.length ? [{ title: title(row), url: row.id, icon: icon || Folder, children }] : [];
      }
      const routeKey = typeof row.routeKey === 'string' ? row.routeKey : '';
      const routePath = typeof row.routePath === 'string' ? row.routePath : '';
      const componentKey = typeof row.componentKey === 'string' ? row.componentKey : '';
      if (row.kind !== 'menu' || !show(routeKey)) return [];
      return [
        {
          title: title(row),
          url: (platform ? 'platform/' : 'tenant/') + routePath,
          icon: icon || (platform ? platformRoutes : tenantRoutes)[componentKey]?.icon || Settings,
          onSelect: () => select(routePath, componentKey),
        },
      ];
    });
  }
  return links(normalizeTree(items).roots);
}
