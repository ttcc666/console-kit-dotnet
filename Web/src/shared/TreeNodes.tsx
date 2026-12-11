// 递归呈现树节点及其子节点。
import type { ReactNode } from 'react';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { Button } from '@/components/ui/button';
import { ChevronDown } from 'lucide-react';
import { useTranslator } from './workspace-context';

export type TreeNodeItem<TSelf = unknown> = {
  id: string;
  label?: string | null;
  name?: string | null;
  children: TSelf[];
};

/**
 * 按层递归呈现菜单节点，有子项时提供展开按钮；空列表或深度超过 60 时结束。
 */
export function TreeNodes<T extends TreeNodeItem<T>>({
  items,
  render,
  depth = 0,
}: {
  items: T[];
  render: (node: T) => ReactNode;
  depth?: number;
}) {
  const t = useTranslator();
  if (!items.length || depth > 60) return null;
  return (
    <ul className={depth ? 'ms-4 border-s border-border ps-3' : ''}>
      {items.map((node) => (
        <li key={node.id} className="my-1 min-w-0">
          {node.children.length ? (
            <Collapsible defaultOpen>
              <div className="flex flex-wrap items-center gap-x-1 rounded-md px-2 py-1 text-sm hover:bg-muted/45">
                <CollapsibleTrigger asChild>
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    className="group/tree"
                    aria-label={t('shell.toggle_tree_node', {
                      name: node.label || node.name || node.id,
                    })}
                  >
                    <ChevronDown
                      aria-hidden="true"
                      className="transition-transform group-data-[state=closed]/tree:-rotate-90"
                    />
                  </Button>
                </CollapsibleTrigger>
                {render(node)}
              </div>
              <CollapsibleContent>
                <TreeNodes items={node.children} render={render} depth={depth + 1} />
              </CollapsibleContent>
            </Collapsible>
          ) : (
            <div className="rounded-md px-2 py-1 text-sm hover:bg-muted/45">{render(node)}</div>
          )}
        </li>
      ))}
    </ul>
  );
}
