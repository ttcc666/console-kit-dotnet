// 将登录会话与工作区页面组合为应用入口。
import { NavigationProgress } from '@/components/navigation-progress';
import { SessionGate } from '@/features/auth/SessionGate';
import type { SignedInSession } from '@/features/auth/session';
import { Outlet, useRouterState } from '@tanstack/react-router';
import { createContext, lazy, Suspense, useContext, type ReactNode } from 'react';

const Workspace = lazy(() => import('./Workspace').then((m) => ({ default: m.Workspace })));
const Session = createContext<{ session: SignedInSession; notices: ReactNode } | null>(null);
/**
 * 在登录边界内渲染当前路由，并在路由切换期间显示导航进度。
 * @returns 传给 React 渲染的界面内容。
 */
export function App() {
  const navigating = useRouterState({
    /**
     * 提取路由器的加载标志，避免因其他路由字段变化而刷新进度条。
     * @param state - TanStack Router 提供的导航状态快照。
     * @returns 是否有路由正在加载。
     */
    select: (state) => state.isLoading,
  });
  return (
    <SessionGate>
      {(session, notices) => (
        <Session.Provider value={{ session, notices }}>
          {navigating && <NavigationProgress />}
          <Outlet />
        </Session.Provider>
      )}
    </SessionGate>
  );
}
/**
 * 从会话上下文取得已登录用户，使用 Suspense 等待工作区模块加载。
 * @returns 工作区元素；缺少会话上下文时返回 null。
 */
export function WorkspaceOutlet() {
  const current = useContext(Session);
  if (!current) return null;
  return (
    <Suspense fallback={<NavigationProgress />}>
      <Workspace key={current.session.me.email} {...current} />
    </Suspense>
  );
}
