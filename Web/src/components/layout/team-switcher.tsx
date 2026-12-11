// 展示当前团队或租户，并将切换操作交给上层处理。
import { ChevronsUpDown, PanelsTopLeft } from 'lucide-react'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import {
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  useSidebar,
} from '@/components/ui/sidebar'
import { type Team } from './types'
import { useDirection } from '@/context/direction-provider'
import type { WorkspaceValue } from '@/shared/workspace-context'

type TeamSwitcherProps = {
  teams: Team[]
  activeId: string
  onSelect: (id: string) => void
  t: WorkspaceValue['t']
}

// Keep the upstream team switcher UI, but only accept tenants authorised by the API.
/**
 * 在菜单中列出可切换的工作区，当前 ID 无匹配时展示默认工作区信息。
 * @param props - 构造 TeamSwitcher 的属性对象。
 * @param props.teams - 可供切换的工作区列表。
 * @param props.activeId - 当前工作区 ID。
 * @param props.onSelect - 提交所选工作区 ID 的回调。
 * @returns 以 SidebarMenu 为根的界面节点。
 */
export function TeamSwitcher({ teams, activeId, onSelect, t }: TeamSwitcherProps) {
  const { isMobile, setOpenMobile } = useSidebar()
  const { dir } = useDirection()
  const activeTeam = teams.find((team) => team.id === activeId) ?? {
    id: '', name: 'Console Kit', logo: PanelsTopLeft, plan: t('shell.workspace'),
  }
  /**
   * 关闭移动端侧栏，再将工作区 ID 交给选择回调。
   * @param id - 准备切换到的工作区 ID。
   */
  const choose = (id: string) => { setOpenMobile(false); onSelect(id) }

  return (
    <SidebarMenu>
      <SidebarMenuItem>
        <DropdownMenu>
          <DropdownMenuTrigger asChild>
            <SidebarMenuButton
              size='lg'
              aria-label={t('shell.switch_tenant')}
              className='data-[state=open]:bg-sidebar-accent data-[state=open]:text-sidebar-accent-foreground'
            >
              <div className='flex aspect-square size-8 items-center justify-center rounded-lg bg-sidebar-primary text-sidebar-primary-foreground'>
                <activeTeam.logo className='size-4' />
              </div>
              <div className='grid flex-1 text-start text-sm leading-tight'>
                <span className='truncate font-semibold'>
                  {activeTeam.name}
                </span>
                <span className='truncate text-xs'>{activeTeam.plan}</span>
              </div>
              <ChevronsUpDown className='ms-auto' />
            </SidebarMenuButton>
          </DropdownMenuTrigger>
          <DropdownMenuContent
            className='w-(--radix-dropdown-menu-trigger-width) min-w-56 rounded-lg'
            align='start'
            side={isMobile ? 'bottom' : dir === 'rtl' ? 'left' : 'right'}
            sideOffset={4}
          >
            <DropdownMenuLabel className='text-xs text-muted-foreground'>
              {t('shell.available_tenants')}
            </DropdownMenuLabel>
            {teams.map((team) => (
              <DropdownMenuItem
                key={team.id}
                onSelect={() => choose(team.id)}
                className='gap-2 p-2'
              >
                <div className='flex size-6 items-center justify-center rounded-sm border'>
                  <team.logo className='size-4 shrink-0' />
                </div>
                {team.name}
              </DropdownMenuItem>
            ))}
            <DropdownMenuSeparator />
            <DropdownMenuItem className='gap-2 p-2' onSelect={() => choose('')}>
              <div className='flex size-6 items-center justify-center rounded-md border bg-background'>
                <PanelsTopLeft className='size-4' />
              </div>
              <div className='font-medium text-muted-foreground'>{t('shell.return_workspace')}</div>
            </DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>
      </SidebarMenuItem>
    </SidebarMenu>
  )
}
