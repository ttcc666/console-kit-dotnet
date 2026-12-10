// 把菜单节点整理成树形结构，供导航和树视图共用。
import { asArray } from '@/shared/admin';

export type TreeBranch<T extends Record<string, unknown> = Record<string, unknown>> = T & {
  id: string;
  name?: string;
  label?: string;
  editVersion?: number;
  parentId: string | null;
  children: TreeBranch<T>[];
};

export type MenuTreeNode = TreeBranch<Record<string, unknown>>;

/**
 * 汇总扁平或嵌套节点，去重后按父标识连接；无父节点或存在循环的节点保留为根。
 */
export function normalizeTree<T extends Record<string, unknown> = Record<string, unknown>>(
  items: readonly T[] | unknown,
): { roots: TreeBranch<T>[]; rows: TreeBranch<T>[] } {
  const nodes = new Map<string, TreeBranch<T>>();
  function visit(rows: unknown, parentId: string | null = null, depth = 0) {
    if (depth > 60) return;
    for (const row of asArray<Record<string, unknown>>(rows)) {
      const id = String(row.id ?? '');
      if (!id || nodes.has(id)) continue;
      const parentRaw = row.parentId ?? row.parent ?? parentId;
      nodes.set(id, {
        ...(row as T),
        id,
        name: typeof row.name === 'string' ? row.name : undefined,
        label: typeof row.label === 'string' ? row.label : undefined,
        editVersion: typeof row.editVersion === 'number' ? row.editVersion : undefined,
        parentId: parentRaw == null ? null : String(parentRaw),
        children: [],
      });
      visit(row.children, id, depth + 1);
    }
  }
  visit(items);
  const roots: TreeBranch<T>[] = [];
  for (const row of nodes.values()) {
    const parent = row.parentId == null ? null : nodes.get(String(row.parentId));
    if (!parent || parent === row) {
      roots.push(row);
      continue;
    }
    let cycle = false;
    let cursor: TreeBranch<T> | undefined = parent;
    const seen = new Set([row.id]);
    while (cursor) {
      if (seen.has(cursor.id)) {
        cycle = true;
        break;
      }
      seen.add(cursor.id);
      cursor = cursor.parentId == null ? undefined : nodes.get(String(cursor.parentId));
    }
    if (cycle) roots.push(row);
    else parent.children.push(row);
  }
  return { roots, rows: [...nodes.values()] };
}
