// 从命令菜单中搜索并打开工作区导航项。
import { useEffect, useId, useRef, useState } from 'react'
import { Monitor, Moon, Search, Sun } from 'lucide-react'
import { useTheme } from '@/context/theme-provider'
import type { NavGroup, NavItem, NavLink } from './layout/types'
import { Button } from './ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from './ui/dialog'
import { Input } from './ui/input'
import type { WorkspaceValue } from '@/shared/workspace-context'

/**
 * 按分组收集导航及主题命令，支持搜索、快捷键打开、键盘选中和关闭后恢复焦点。
 * @param props - 构造 CommandMenu 的属性对象。
 * @param props.groups - 可在命令菜单或侧栏中展示的导航分组。
 * @returns 以 Dialog 为根的界面节点。
 */
export function CommandMenu({ groups, t }: { groups: NavGroup[]; t: WorkspaceValue['t'] }) {
  const { setTheme } = useTheme()
  const [open, setOpen] = useState(false)
  const [query, setQuery] = useState('')
  const [index, setIndex] = useState(0)
  const listId = useId()
  const shortcutFocus = useRef<HTMLElement | null>(null)
  const input = useRef<HTMLInputElement>(null)
  const shortcut = /Mac|iPhone|iPad/.test(navigator.platform) ? '⌘ K' : 'Ctrl K'
  const themeGroup: NavGroup = { title: t('shell.theme'), items: [
    { title: t('shell.theme_system'), url: 'system', icon: Monitor,
    /**
     * 选择跟随系统主题模式并保存偏好。
     */
    onSelect: () => setTheme('system') },
    { title: t('shell.theme_light'), url: 'light', icon: Sun,
    /**
     * 选择浅色主题模式并保存偏好。
     */
    onSelect: () => setTheme('light') },
    { title: t('shell.theme_dark'), url: 'dark', icon: Moon,
    /**
     * 选择深色主题模式并保存偏好。
     */
    onSelect: () => setTheme('dark') },
  ] }
  const needle = query.trim().toLocaleLowerCase()
  function commands(group: string, items: NavItem[]): { group: string; item: NavLink }[] {
    return items.flatMap(item => 'children' in item
      ? commands(group + ' / ' + item.title, item.children)
      : [{ group, item }])
  }
  const matches = [...groups, themeGroup].flatMap(group => commands(group.title, group.items))
    .filter(({group, item}) => (group + ' ' + item.title + ' ' + item.url).toLocaleLowerCase().includes(needle))
  const active = Math.min(index, matches.length - 1)
  const activeId = active < 0 ? undefined : listId + '-' + active

  /**
   * 清空搜索词并重置高亮索引，再按指定状态打开或关闭命令面板。
   * @param next - 本次操作完成后的展开状态。
   */
  function toggle(next: boolean) {
    setQuery('')
    setIndex(0)
    setOpen(next)
  }
  useEffect(() => {
    /**
     * 处理 Ctrl/Cmd+K 快捷键，排除输入法组合、长按重复和已有弹层冲突。
     * @param event - 当前交互传入的事件对象。
     */
    function keydown(event: KeyboardEvent) {
      if (!(event.metaKey || event.ctrlKey) || event.key.toLowerCase() !== 'k' || event.isComposing || event.repeat) return
      if (!open && document.querySelector(':is([role="dialog"],[role="alertdialog"],[role="menu"],[role="listbox"]):not([data-state="closed"])')) return
      event.preventDefault()
      if (!open) shortcutFocus.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
      toggle(!open)
    }
    window.addEventListener('keydown', keydown)
    return () => window.removeEventListener('keydown', keydown)
  }, [open])
  useEffect(() => {
    if (open && activeId) document.getElementById(activeId)?.scrollIntoView({ block: 'nearest' })
  }, [open, activeId, query])
  /**
   * 收起命令面板并执行匹配列表中指定位置的命令。
   * @param i - 命令过滤结果中的零基索引。
   */
  function execute(i: number) {
    toggle(false)
    matches[i].item.onSelect()
  }
  return (
    <Dialog open={open} onOpenChange={toggle}>
      <DialogTrigger asChild>
        <Button variant="outline" aria-label={t('shell.command_search')} className="size-9 justify-start text-muted-foreground md:h-9 md:w-40">
          <Search /><span className="hidden md:inline">{t('shell.search')}</span>
          <kbd className="ms-auto hidden rounded border px-1 text-xs md:inline">{shortcut}</kbd>
        </Button>
      </DialogTrigger>
      <DialogContent className="flex max-h-[80dvh] flex-col gap-0 overflow-hidden p-0" onOpenAutoFocus={event => {
        // 打开命令面板后阻止默认焦点移动，并直接聚焦搜索框。
        event.preventDefault(); input.current?.focus()
      }} onCloseAutoFocus={event => {
        // 关闭面板时恢复快捷键打开前的焦点，并清理记录。
        const previous = shortcutFocus.current
        if (previous?.isConnected && previous !== document.body) { event.preventDefault(); previous.focus() }
        shortcutFocus.current = null
      }}>
        <DialogTitle className="sr-only">{t('shell.command_search')}</DialogTitle>
        <DialogDescription className="sr-only">{t('shell.command_search_help')}</DialogDescription>
        <div className="flex items-center gap-2 border-b ps-4 pe-12 py-2">
          <Search className="size-4 shrink-0 text-muted-foreground" />
          <Input ref={input} role="combobox" aria-label={t('shell.command_search')} aria-expanded={open} aria-autocomplete="list"
            aria-controls={listId} aria-activedescendant={activeId} placeholder={t('shell.command_search_placeholder')} value={query}
            className="border-0 px-1 shadow-none focus-visible:ring-0" onChange={e => { /* 更新搜索词并从第一个匹配项重新选择。 */ setQuery(e.target.value); setIndex(0) }}
            onKeyDown={e => {
              // 排除输入法组合事件，用上下键循环选择命令、回车执行。
              if (e.nativeEvent.isComposing || e.nativeEvent.keyCode === 229 || !matches.length) return
              if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                e.preventDefault()
                setIndex((active + (e.key === 'ArrowDown' ? 1 : -1) + matches.length) % matches.length)
              } else if (e.key === 'Enter') { e.preventDefault(); execute(active) }
            }} />
        </div>
        <div id={listId} role="listbox" aria-label={t('shell.search_results')} className="min-h-0 max-h-80 overflow-y-auto p-2">
          {matches.map(({ item, group }, i) => (
            <div key={group + ':' + item.url}>
              {matches[i - 1]?.group !== group && <div aria-hidden="true" className="px-2 pt-2 pb-1 text-xs text-muted-foreground">{group}</div>}
              <Button id={listId + '-' + i} role="option" aria-selected={active === i} tabIndex={-1}
                variant="ghost" className="w-full justify-start aria-selected:bg-accent" onClick={() => execute(i)}>
                {item.icon && <item.icon />}<span className="truncate">{item.title}</span>
              </Button>
            </div>
          ))}
        </div>
        {!matches.length && <p role="status" className="p-4 text-center text-sm text-muted-foreground">{t('shell.no_search_results')}</p>}
      </DialogContent>
    </Dialog>
  )
}
