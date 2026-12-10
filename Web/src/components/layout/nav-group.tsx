// 根据导航分组渲染链接与可折叠条目。
import { type ReactNode, useState } from 'react'
import {
  SidebarGroup,
  SidebarGroupLabel,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  useSidebar,
} from '@/components/ui/sidebar'
import { ChevronRight } from 'lucide-react'
import { Badge } from '../ui/badge'
import { type NavItem, type NavGroup as NavGroupProps } from './types'

// The upstream flat navigation is bound to the authorised modules rather than to
// the demo routes. Sidebar grouping, buttons, tooltips and mobile state stay upstream.
/**
 * 将一组导航项按原顺序渲染，并把当前路径用于标记激活项。
 * @param props - 构造 NavGroup 的属性对象。
 * @param props.title - 区域的可见标题。
 * @param props.items - 要依次展示或整理的条目。
 * @param props.active - 当前激活的导航地址。
 * @returns 以 SidebarGroup 为根的界面节点。
 */
export function NavGroup({ title, items, active }: NavGroupProps & { active: string }) {
  return (
    <SidebarGroup>
      <SidebarGroupLabel>{title}</SidebarGroupLabel>
      <SidebarMenu>
        {items.map((item) => <SidebarMenuLink key={item.url} item={item} href={active} />)}
      </SidebarMenu>
    </SidebarGroup>
  )
}

/**
 * 在导航标题旁显示紧凑徽标。
 * @param props - 构造 NavBadge 的属性对象。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 Badge 为根的界面节点。
 */
function NavBadge({ children }: { children: ReactNode }) {
  return <Badge className='rounded-full px-1 py-0 text-xs'>{children}</Badge>
}

/**
 * 根据当前路径设置活动项及 aria-current，点击后关闭移动侧栏并调用导航操作。
 * @param props - 构造 SidebarMenuLink 的属性对象。
 * @param props.item - 当前导航项的信息和激活动作。
 * @param props.href - 当前页面地址，用于标记活动项。
 * @returns 以 SidebarMenuItem 为根的界面节点。
 */
function SidebarMenuLink({ item, href }: { item: NavItem; href: string }) {
  const { setOpenMobile, setOpen, state, isMobile } = useSidebar()
  const [expanded, setExpanded] = useState(true)
  if ('children' in item) return (
    <SidebarMenuItem>
      <SidebarMenuButton type='button' tooltip={item.title} aria-expanded={expanded && (isMobile || state === 'expanded')}
        onClick={() => {
          if (!isMobile && state === 'collapsed') { setOpen(true); setExpanded(true) }
          else setExpanded(!expanded)
        }}>
        {item.icon && <item.icon />}<span>{item.title}</span><ChevronRight className={expanded ? 'ms-auto rotate-90' : 'ms-auto'} />
      </SidebarMenuButton>
      {expanded && (isMobile || state === 'expanded') && <SidebarMenu className='ms-3 w-auto border-s ps-1'>
        {item.children.map(child => <SidebarMenuLink key={child.url} item={child} href={href} />)}
      </SidebarMenu>}
    </SidebarMenuItem>
  )
  return (
    <SidebarMenuItem>
      <SidebarMenuButton
        type='button'
        isActive={href === item.url}
        tooltip={item.title}
        aria-current={href === item.url ? 'page' : undefined}
        onClick={() => { /* 先关闭移动导航，再打开用户选中的页面。 */ setOpenMobile(false); item.onSelect() }}
      >
        {item.icon && <item.icon />}
        <span>{item.title}</span>
        {item.badge && <NavBadge>{item.badge}</NavBadge>}
      </SidebarMenuButton>
    </SidebarMenuItem>
  )
}
