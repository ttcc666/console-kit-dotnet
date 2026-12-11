// 根据当前工作区的导航数据渲染应用侧栏。
import { useLayout } from '@/context/layout-provider'
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarHeader,
  SidebarRail,
} from '@/components/ui/sidebar'
import { NavGroup } from './nav-group'
import { TeamSwitcher } from './team-switcher'
import { type NavGroup as NavigationGroup, type Team } from './types'
import type { ReactNode } from 'react'
import type { WorkspaceValue } from '@/shared/workspace-context'

export type AppSidebarProps = {
  teams: Team[]
  teamId: string
  chooseTeam: (id: string) => void
  groups: NavigationGroup[]
  active: string
  footer: ReactNode
  t: WorkspaceValue['t']
}

/**
 * 用布局偏好构建侧栏，组合工作区切换器、分组导航和页脚。
 * @param props - 构造 AppSidebar 的属性对象。
 * @param props.teams - 可供切换的工作区列表。
 * @param props.teamId - 当前工作区 ID。
 * @param props.chooseTeam - 接收所选工作区 ID 的回调。
 * @param props.groups - 可在命令菜单或侧栏中展示的导航分组。
 * @param props.active - 当前激活的导航地址。
 * @param props.footer - 放入侧栏底部的内容。
 * @returns 以 Sidebar 为根的界面节点。
 */
export function AppSidebar({ teams, teamId, chooseTeam, groups, active, footer, t }: AppSidebarProps) {
  const { collapsible, variant } = useLayout()
  return (
    <Sidebar collapsible={collapsible} variant={variant}>
      <SidebarHeader>
        <TeamSwitcher teams={teams} activeId={teamId} onSelect={chooseTeam} t={t} />
      </SidebarHeader>
      <SidebarContent>
        {groups.map((props) => (
          <NavGroup key={props.id ?? props.title} active={active} {...props} />
        ))}
      </SidebarContent>
      <SidebarFooter>
        {footer}
      </SidebarFooter>
      <SidebarRail />
    </Sidebar>
  )
}
