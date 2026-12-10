// 提供下拉菜单的菜单项、分隔线及子菜单。
import * as React from 'react'
import { useDirection } from '@/context/direction-provider'
import * as DropdownMenuPrimitive from '@radix-ui/react-dropdown-menu'
import { CheckIcon, ChevronRightIcon, CircleIcon } from 'lucide-react'
import { cn } from '@/lib/utils'

/**
 * 读取页面书写方向，提供下拉菜单与触发器共享的状态。
 * @param props - 构造 DropdownMenu 的属性对象。 转交给 DropdownMenuPrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 DropdownMenuPrimitive.Root 为根的界面节点。
 */
function DropdownMenu({
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.Root>) {
  const { dir } = useDirection()
  return <DropdownMenuPrimitive.Root dir={dir} data-slot='dropdown-menu' {...props} />
}

/**
 * 将菜单子树挂载到独立容器，便于避开父级裁切。
 * @param props - 构造 DropdownMenuPortal 的属性对象。 转交给 DropdownMenuPrimitive.Portal 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 DropdownMenuPrimitive.Portal 为根的界面节点。
 */
function DropdownMenuPortal({
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.Portal>) {
  return (
    <DropdownMenuPrimitive.Portal data-slot='dropdown-menu-portal' {...props} />
  )
}

/**
 * 创建开启下拉菜单的触发元素。
 * @param props - 构造 DropdownMenuTrigger 的属性对象。 转交给 DropdownMenuPrimitive.Trigger 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 DropdownMenuPrimitive.Trigger 为根的界面节点。
 */
function DropdownMenuTrigger({
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.Trigger>) {
  return (
    <DropdownMenuPrimitive.Trigger
      data-slot='dropdown-menu-trigger'
      {...props}
    />
  )
}

/**
 * 通过 portal 呈现相对触发器定位的菜单面板，并限制内容最大高度。
 * @param props - 构造 DropdownMenuContent 的属性对象。 转交给 DropdownMenuPrimitive.Content 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.sideOffset - 浮层与触发元素之间的间距，单位为像素，默认 4。
 * @returns 以 DropdownMenuPrimitive.Portal 为根的界面节点。
 */
function DropdownMenuContent({
  className,
  sideOffset = 4,
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.Content>) {
  return (
    <DropdownMenuPrimitive.Portal>
      <DropdownMenuPrimitive.Content
        data-slot='dropdown-menu-content'
        sideOffset={sideOffset}
        className={cn(
          'z-50 max-h-(--radix-dropdown-menu-content-available-height) min-w-32 origin-(--radix-dropdown-menu-content-transform-origin) overflow-x-hidden overflow-y-auto rounded-md border bg-popover p-1 text-popover-foreground shadow-md data-[side=bottom]:slide-in-from-top-2 data-[side=left]:slide-in-from-right-2 data-[side=right]:slide-in-from-left-2 data-[side=top]:slide-in-from-bottom-2 data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=closed]:zoom-out-95 data-[state=open]:animate-in data-[state=open]:fade-in-0 data-[state=open]:zoom-in-95',
          className
        )}
        {...props}
      />
    </DropdownMenuPrimitive.Portal>
  )
}

/**
 * 把相关菜单项组合为同一语义组。
 * @param props - 构造 DropdownMenuGroup 的属性对象。 转交给 DropdownMenuPrimitive.Group 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 DropdownMenuPrimitive.Group 为根的界面节点。
 */
function DropdownMenuGroup({
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.Group>) {
  return (
    <DropdownMenuPrimitive.Group data-slot='dropdown-menu-group' {...props} />
  )
}

/**
 * 呈现可选择的菜单动作，支持缩进与危险操作外观。
 * @param props - 构造 DropdownMenuItem 的属性对象。 转交给 DropdownMenuPrimitive.Item 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.inset - 是否增加前导缩进。
 * @param props.variant - 外观变体，控制颜色或布局，默认 'default'。
 * @returns 以 DropdownMenuPrimitive.Item 为根的界面节点。
 */
function DropdownMenuItem({
  className,
  inset,
  variant = 'default',
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.Item> & {
  inset?: boolean
  variant?: 'default' | 'destructive'
}) {
  return (
    <DropdownMenuPrimitive.Item
      data-slot='dropdown-menu-item'
      data-inset={inset}
      data-variant={variant}
      className={cn(
        "relative flex cursor-default items-center gap-2 rounded-sm px-2 py-1.5 text-sm outline-hidden select-none focus:bg-accent focus:text-accent-foreground data-disabled:pointer-events-none data-disabled:opacity-50 data-inset:ps-8 data-[variant=destructive]:text-destructive data-[variant=destructive]:focus:bg-destructive/10 data-[variant=destructive]:focus:text-destructive dark:data-[variant=destructive]:focus:bg-destructive/20 [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4 [&_svg:not([class*='text-'])]:text-muted-foreground data-[variant=destructive]:*:[svg]:text-destructive!",
        className
      )}
      {...props}
    />
  )
}

/**
 * 呈现可独立勾选的菜单项，并显示勾选指示。
 * @param props - 构造 DropdownMenuCheckboxItem 的属性对象。 转交给 DropdownMenuPrimitive.CheckboxItem 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @param props.checked - 当前勾选状态。
 * @returns 以 DropdownMenuPrimitive.CheckboxItem 为根的界面节点。
 */
function DropdownMenuCheckboxItem({
  className,
  children,
  checked,
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.CheckboxItem>) {
  return (
    <DropdownMenuPrimitive.CheckboxItem
      data-slot='dropdown-menu-checkbox-item'
      className={cn(
        "relative flex cursor-default items-center gap-2 rounded-sm py-1.5 ps-8 pe-2 text-sm outline-hidden select-none focus:bg-accent focus:text-accent-foreground data-disabled:pointer-events-none data-disabled:opacity-50 [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4",
        className
      )}
      checked={checked}
      {...props}
    >
      <span className='pointer-events-none absolute inset-s-2 flex size-3.5 items-center justify-center'>
        <DropdownMenuPrimitive.ItemIndicator>
          <CheckIcon className='size-4' />
        </DropdownMenuPrimitive.ItemIndicator>
      </span>
      {children}
    </DropdownMenuPrimitive.CheckboxItem>
  )
}

/**
 * 关联一组互斥的菜单项及其当前选中值。
 * @param props - 构造 DropdownMenuRadioGroup 的属性对象。 转交给 DropdownMenuPrimitive.RadioGroup 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 DropdownMenuPrimitive.RadioGroup 为根的界面节点。
 */
function DropdownMenuRadioGroup({
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.RadioGroup>) {
  return (
    <DropdownMenuPrimitive.RadioGroup
      data-slot='dropdown-menu-radio-group'
      {...props}
    />
  )
}

/**
 * 渲染单选菜单项，并在当前值匹配时显示选中指示。
 * @param props - 构造 DropdownMenuRadioItem 的属性对象。 转交给 DropdownMenuPrimitive.RadioItem 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 DropdownMenuPrimitive.RadioItem 为根的界面节点。
 */
function DropdownMenuRadioItem({
  className,
  children,
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.RadioItem>) {
  return (
    <DropdownMenuPrimitive.RadioItem
      data-slot='dropdown-menu-radio-item'
      className={cn(
        "relative flex cursor-default items-center gap-2 rounded-sm py-1.5 ps-8 pe-2 text-sm outline-hidden select-none focus:bg-accent focus:text-accent-foreground data-disabled:pointer-events-none data-disabled:opacity-50 [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4",
        className
      )}
      {...props}
    >
      <span className='pointer-events-none absolute inset-s-2 flex size-3.5 items-center justify-center'>
        <DropdownMenuPrimitive.ItemIndicator>
          <CircleIcon className='size-2 fill-current' />
        </DropdownMenuPrimitive.ItemIndicator>
      </span>
      {children}
    </DropdownMenuPrimitive.RadioItem>
  )
}

/**
 * 显示菜单分组标题，支持与缩进菜单项对齐。
 * @param props - 构造 DropdownMenuLabel 的属性对象。 转交给 DropdownMenuPrimitive.Label 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.inset - 是否增加前导缩进。
 * @returns 以 DropdownMenuPrimitive.Label 为根的界面节点。
 */
function DropdownMenuLabel({
  className,
  inset,
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.Label> & {
  inset?: boolean
}) {
  return (
    <DropdownMenuPrimitive.Label
      data-slot='dropdown-menu-label'
      data-inset={inset}
      className={cn(
        'px-2 py-1.5 text-sm font-medium data-inset:ps-8',
        className
      )}
      {...props}
    />
  )
}

/**
 * 在相邻的菜单项或分组之间绘制分割线。
 * @param props - 构造 DropdownMenuSeparator 的属性对象。 转交给 DropdownMenuPrimitive.Separator 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 DropdownMenuPrimitive.Separator 为根的界面节点。
 */
function DropdownMenuSeparator({
  className,
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.Separator>) {
  return (
    <DropdownMenuPrimitive.Separator
      data-slot='dropdown-menu-separator'
      className={cn('-mx-1 my-1 h-px bg-border', className)}
      {...props}
    />
  )
}

/**
 * 在菜单项末端展示快捷键文字。
 * @param props - 构造 DropdownMenuShortcut 的属性对象。 转交给 span 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 span 为根的界面节点。
 */
function DropdownMenuShortcut({
  className,
  ...props
}: React.ComponentProps<'span'>) {
  return (
    <span
      data-slot='dropdown-menu-shortcut'
      className={cn(
        'ms-auto text-xs tracking-widest text-muted-foreground',
        className
      )}
      {...props}
    />
  )
}

/**
 * 为嵌套菜单提供独立的展开状态。
 * @param props - 构造 DropdownMenuSub 的属性对象。 转交给 DropdownMenuPrimitive.Sub 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 DropdownMenuPrimitive.Sub 为根的界面节点。
 */
function DropdownMenuSub({
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.Sub>) {
  return <DropdownMenuPrimitive.Sub data-slot='dropdown-menu-sub' {...props} />
}

/**
 * 为子菜单渲染带方向提示的入口。
 * @param props - 构造 DropdownMenuSubTrigger 的属性对象。 转交给 DropdownMenuPrimitive.SubTrigger 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.inset - 是否增加前导缩进。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 DropdownMenuPrimitive.SubTrigger 为根的界面节点。
 */
function DropdownMenuSubTrigger({
  className,
  inset,
  children,
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.SubTrigger> & {
  inset?: boolean
}) {
  return (
    <DropdownMenuPrimitive.SubTrigger
      data-slot='dropdown-menu-sub-trigger'
      data-inset={inset}
      className={cn(
        'flex cursor-default items-center rounded-sm px-2 py-1.5 text-sm outline-hidden select-none focus:bg-accent focus:text-accent-foreground data-inset:ps-8 data-[state=open]:bg-accent data-[state=open]:text-accent-foreground',
        className
      )}
      {...props}
    >
      {children}
      <ChevronRightIcon className='ms-auto size-4' />
    </DropdownMenuPrimitive.SubTrigger>
  )
}

/**
 * 承载相邻层级的子菜单项，使用独立浮层及开合动画。
 * @param props - 构造 DropdownMenuSubContent 的属性对象。 转交给 DropdownMenuPrimitive.SubContent 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 DropdownMenuPrimitive.SubContent 为根的界面节点。
 */
function DropdownMenuSubContent({
  className,
  ...props
}: React.ComponentProps<typeof DropdownMenuPrimitive.SubContent>) {
  return (
    <DropdownMenuPrimitive.SubContent
      data-slot='dropdown-menu-sub-content'
      className={cn(
        'z-50 min-w-32 origin-(--radix-dropdown-menu-content-transform-origin) overflow-hidden rounded-md border bg-popover p-1 text-popover-foreground shadow-lg data-[side=bottom]:slide-in-from-top-2 data-[side=left]:slide-in-from-right-2 data-[side=right]:slide-in-from-left-2 data-[side=top]:slide-in-from-bottom-2 data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=closed]:zoom-out-95 data-[state=open]:animate-in data-[state=open]:fade-in-0 data-[state=open]:zoom-in-95',
        className
      )}
      {...props}
    />
  )
}

export {
  DropdownMenu,
  DropdownMenuPortal,
  DropdownMenuTrigger,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuLabel,
  DropdownMenuItem,
  DropdownMenuCheckboxItem,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
  DropdownMenuShortcut,
  DropdownMenuSub,
  DropdownMenuSubTrigger,
  DropdownMenuSubContent,
}
