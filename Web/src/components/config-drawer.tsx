// 在设置抽屉中切换主题、文字方向及工作区布局。
import type { ReactNode } from 'react'
import { Check, RotateCcw, Settings } from 'lucide-react'
import { IconDir } from '@/assets/custom/icon-dir'
import { IconLayoutCompact } from '@/assets/custom/icon-layout-compact'
import { IconLayoutDefault } from '@/assets/custom/icon-layout-default'
import { IconLayoutFull } from '@/assets/custom/icon-layout-full'
import { IconSidebarFloating } from '@/assets/custom/icon-sidebar-floating'
import { IconSidebarInset } from '@/assets/custom/icon-sidebar-inset'
import { IconSidebarSidebar } from '@/assets/custom/icon-sidebar-sidebar'
import { IconThemeDark } from '@/assets/custom/icon-theme-dark'
import { IconThemeLight } from '@/assets/custom/icon-theme-light'
import { IconThemeSystem } from '@/assets/custom/icon-theme-system'
import { useDirection } from '@/context/direction-provider'
import { useLayout } from '@/context/layout-provider'
import { useTheme } from '@/context/theme-provider'
import { Button } from './ui/button'
import { Input } from './ui/input'
import { Label } from './ui/label'
import { Sheet, SheetContent, SheetDescription, SheetFooter, SheetHeader, SheetTitle, SheetTrigger } from './ui/sheet'
import { useSidebar } from './ui/sidebar'

/**
 * 用一组互斥按钮展示设置选项，当值偏离初始值时显示恢复按钮。
 * @typeParam T - 选项值的字符串类型。
 * @param props - 构造 Choices 的属性对象。
 * @param props.title - 区域的可见标题。
 * @param props.options - 每项含标识与展示内容的界面设置选项。
 * @param props.value - 当前生效的选项标识。
 * @param props.initial - 用于恢复操作的初始选项。
 * @param props.change - 选择新值时调用的更新方法。
 * @returns 以 fieldset 为根的界面节点。
 */
function Choices<T extends string>({ title, options, value, initial, change }: {
  title: string
  options: ReadonlyArray<readonly [T, string, ReactNode]>
  value: T
  initial: T
  change: (value: T) => void
}) {
  return (
    <fieldset>
      <legend className="mb-2 text-sm font-semibold text-muted-foreground">
        {title}
        {value !== initial && (
          <Button type="button" size="icon" variant="ghost" className="ms-1 size-6"
            aria-label={'恢复默认' + title} onClick={() => change(initial)}><RotateCcw /></Button>
        )}
      </legend>
      <div className="grid grid-cols-3 gap-3">
        {options.map(([key, label, preview]) => (
          <Label key={key} className="relative flex cursor-pointer flex-col gap-1 text-center text-xs">
            <Input type="radio" className="peer sr-only" name={title} value={key} checked={key === value}
              onChange={() => change(key)} />
            <span aria-hidden="true" className="block w-full rounded-md border bg-muted/30 fill-current text-muted-foreground peer-checked:text-primary peer-checked:ring-2 peer-checked:ring-primary peer-focus-visible:outline-2 peer-focus-visible:outline-offset-4 peer-focus-visible:outline-ring [&>svg]:block [&>svg]:w-full [&>svg:not([data-name^=icon-theme])]:stroke-current">
              {preview}
            </span>
            {value === key && <Check aria-hidden="true" className="absolute -end-1.5 -top-1.5 size-4 rounded-full bg-primary p-0.5 text-primary-foreground" />}
            {label}
          </Label>
        ))}
      </div>
    </fieldset>
  )
}

/**
 * 显示主题、阅读方向和侧栏布局设置，并通过各自上下文写回选择。
 * @returns 以 Sheet 为根的界面节点。
 */
export function ConfigDrawer() {
  const { theme, defaultTheme, setTheme, resetTheme } = useTheme()
  const { variant, defaultVariant, setVariant, collapsible, defaultCollapsible, setCollapsible, resetLayout } = useLayout()
  const { open, setOpen } = useSidebar()
  const { dir, setDir } = useDirection()
  return (
    <Sheet>
      <SheetTrigger asChild>
        <Button type="button" size="icon" variant="ghost" className="rounded-full" aria-label="外观设置">
          <Settings />
        </Button>
      </SheetTrigger>
      <SheetContent className="w-[min(100%,24rem)] gap-6">
        <SheetHeader className="pb-0 text-start">
          <SheetTitle>外观设置</SheetTitle>
          <SheetDescription>调整主题、侧栏和阅读方向。</SheetDescription>
        </SheetHeader>
        <div className="min-h-0 space-y-6 overflow-y-auto px-4 py-2">
          <Choices title="主题" value={theme} initial={defaultTheme} change={setTheme}
            options={[[ 'system', '跟随系统', <IconThemeSystem /> ], [ 'light', '浅色', <IconThemeLight /> ], [ 'dark', '深色', <IconThemeDark /> ]]} />
          <Choices title="侧栏样式" value={variant} initial={defaultVariant} change={setVariant}
            options={[[ 'inset', '内嵌', <IconSidebarInset /> ], [ 'floating', '浮动', <IconSidebarFloating /> ], [ 'sidebar', '常规', <IconSidebarSidebar /> ]]} />
          <Choices<'default' | 'icon' | 'offcanvas'> title="桌面布局" value={open || collapsible === 'none' ? 'default' : collapsible} initial="default"
            change={v => { /* 应用选中的折叠模式，按模式同步侧栏开合。 */ setCollapsible(v === 'default' ? defaultCollapsible : v); setOpen(v === 'default') }}
            options={[[ 'default', '默认', <IconLayoutDefault /> ], [ 'icon', '紧凑', <IconLayoutCompact /> ], [ 'offcanvas', '全宽', <IconLayoutFull /> ]]} />
          <Choices title="阅读方向" value={dir} initial="ltr" change={setDir}
            options={[[ 'ltr', '从左到右', <IconDir dir="ltr" /> ], [ 'rtl', '从右到左', <IconDir dir="rtl" /> ]]} />
        </div>
        <SheetFooter>
          <Button variant="destructive" onClick={() => { /* 分别恢复主题和布局，展开侧栏并恢复从左到右。 */ resetTheme(); resetLayout(); setOpen(true); setDir('ltr') }}>恢复全部默认</Button>
        </SheetFooter>
      </SheetContent>
    </Sheet>
  )
}
