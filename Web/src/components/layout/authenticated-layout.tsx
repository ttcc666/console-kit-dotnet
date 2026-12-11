// 提供登录后页面共用的侧栏、内容区域和布局上下文。
import { getCookie } from '@/lib/cookies'
import { cn } from '@/lib/utils'
import { LayoutProvider } from '@/context/layout-provider'
import { SidebarInset, SidebarProvider } from '@/components/ui/sidebar'
import { AppSidebar, type AppSidebarProps } from '@/components/layout/app-sidebar'
import { SkipToMain } from '@/components/skip-to-main'

type AuthenticatedLayoutProps = {
  children: React.ReactNode
  sidebar: AppSidebarProps
}

// Same upstream shell, injecting the application's authenticated content and menu.
/**
 * 读取上次侧栏展开状态，为登录后的页面提供布局上下文、跳转主内容链接和侧栏。
 * @param props - 构造 AuthenticatedLayout 的属性对象。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @param props.sidebar - 生成侧栏所需的工作区与导航配置。
 * @returns 以 LayoutProvider 为根的界面节点。
 */
export function AuthenticatedLayout({ children, sidebar }: AuthenticatedLayoutProps) {
  const defaultOpen = getCookie('sidebar_state') !== 'false'
  return (
      <LayoutProvider>
        <SidebarProvider defaultOpen={defaultOpen}>
          <SkipToMain t={sidebar.t} />
          <AppSidebar {...sidebar} />
          <SidebarInset
            className={cn(
              // Set content container, so we can use container queries
              '@container/content',

              // If layout is fixed, set the height
              // to 100svh to prevent overflow
              'has-data-[layout=fixed]:h-svh',

              // If layout is fixed and sidebar is inset,
              // set the height to 100svh - spacing (total margins) to prevent overflow
              'peer-data-[variant=inset]:has-data-[layout=fixed]:h-[calc(100svh-(var(--spacing)*4))]'
            )}
          >
            {children}
          </SidebarInset>
        </SidebarProvider>
      </LayoutProvider>
  )
}
