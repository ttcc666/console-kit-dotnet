// 创建应用路由器，将地址变化交给对应的页面组件。
import { Button } from '@/components/ui/button';
import { useTranslator } from '@/shared/workspace-context';
import { createRootRoute, createRoute, createRouter, Link, Outlet } from '@tanstack/react-router';
import { Home } from 'lucide-react';
import { App, WorkspaceOutlet } from './App';

function NotFoundPage() {
  const t = useTranslator();
  return (
    <main className="mx-auto max-w-lg p-8">
      <h1 className="mb-3 text-xl font-semibold">{t('shell.not_found_title')}</h1>
      <Button asChild>
        <Link to="/">
          <Home data-icon="inline-start" aria-hidden="true" />
          {t('shell.not_found_home')}
        </Link>
      </Button>
    </main>
  );
}

const root = createRootRoute({
  component: App,
  /**
   * 提供未知地址的回退视图，并给出返回工作区的链接。
   * @returns 传给 React 渲染的界面内容。
   */
  notFoundComponent: NotFoundPage,
});
const consoleRoute = createRoute({
  /**
   * 为路由树提供此页面的直接父节点。
   * @returns root 路由实例。
   */
  getParentRoute: () => root,
  id: '_console',
  component: WorkspaceOutlet,
});
const picker = createRoute({
  /** 为路由树提供此页面的直接父节点。 @returns consoleRoute 路由实例。 */ getParentRoute: () => consoleRoute,
  path: '/',
});
const tenantPage = createRoute({
  /** 为路由树提供此页面的直接父节点。 @returns consoleRoute 路由实例。 */ getParentRoute: () => consoleRoute,
  path: '/workspace/$tenant/$',
});
const platformPage = createRoute({
  /**
   * 为路由树提供此页面的直接父节点。
   * @returns consoleRoute 路由实例。
   */
  getParentRoute: () => consoleRoute,
  path: '/platform/$',
  /**
   * 校验平台页面的查询参数，仅保留字符串类型的来源租户。
   * @param search - 从 URL 解出的查询参数。
   * @returns 带可选 tenant 字段的查询对象。
   */
  validateSearch: (search: Record<string, unknown>): { tenant?: string } =>
    typeof search.tenant === 'string' ? { tenant: search.tenant } : {},
});

const invitePage = createRoute({
  /** 为路由树提供此页面的直接父节点。 @returns root 路由实例。 */ getParentRoute: () => root,
  path: '/auth/invite',
});
const resetPage = createRoute({
  /** 为路由树提供此页面的直接父节点。 @returns root 路由实例。 */ getParentRoute: () => root,
  path: '/auth/reset',
});
const onboardingPage = createRoute({
  /** 为路由树提供此页面的直接父节点。 @returns root 路由实例。 */ getParentRoute: () => root,
  path: '/auth/onboarding',
});

export const router = createRouter({
  routeTree: root.addChildren([
    consoleRoute.addChildren([picker, tenantPage, platformPage]),
    invitePage,
    resetPage,
    onboardingPage,
  ]),
  defaultPreload: false,
  defaultComponent: Outlet,
});

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router;
  }
}
