// 把路由加载状态转换为页面顶部的导航进度提示。
/**
 * 渲染页面切换中的顶部进度提示，保留可访问名称并适配减少动画设置。
 * @returns 以 div 为根的界面节点。
 */
import { useTranslator } from '@/shared/workspace-context';

export function NavigationProgress() {
  const t = useTranslator();
  return (
    <div
      role="progressbar"
      aria-label={t('shell.opening_page')}
      className="pointer-events-none fixed inset-x-0 top-0 z-[80] h-1 overflow-hidden bg-muted"
    >
      <div className="h-full w-2/3 animate-pulse bg-primary motion-reduce:animate-none" />
    </div>
  );
}
