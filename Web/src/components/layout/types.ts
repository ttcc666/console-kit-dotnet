// 描述侧栏链接、导航分组和切换器选项的数据形状。
import type { ElementType } from 'react'

// Adapted from shadcn-admin: Console Kit uses API-backed navigation and tenant IDs.
export type NavLink = {
  title: string
  url: string
  icon?: ElementType
  badge?: string
  onSelect: () => void
}

export type NavItem = NavLink | { title: string; url: string; icon?: ElementType; children: NavItem[] }
export type NavGroup = { id?: string; title: string; items: NavItem[] }

export type Team = {
  id: string
  name: string
  logo: ElementType
  plan: string
}
