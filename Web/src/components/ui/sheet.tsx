// 通过从边缘展开的面板承载移动端导航或辅助内容。
import * as React from 'react'
import * as SheetPrimitive from '@radix-ui/react-dialog'
import { XIcon } from 'lucide-react'
import { cn } from '@/lib/utils'

/**
 * 建立抽屉面板的开合上下文，连接触发器与内容。
 * @param props - 构造 Sheet 的属性对象。 转交给 SheetPrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 SheetPrimitive.Root 为根的界面节点。
 */
function Sheet({ ...props }: React.ComponentProps<typeof SheetPrimitive.Root>) {
  return <SheetPrimitive.Root data-slot='sheet' {...props} />
}

/**
 * 创建从页面中打开抽屉的触发元素。
 * @param props - 构造 SheetTrigger 的属性对象。 转交给 SheetPrimitive.Trigger 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 SheetPrimitive.Trigger 为根的界面节点。
 */
function SheetTrigger({
  ...props
}: React.ComponentProps<typeof SheetPrimitive.Trigger>) {
  return <SheetPrimitive.Trigger data-slot='sheet-trigger' {...props} />
}

/**
 * 创建关闭所属抽屉的操作元素。
 * @param props - 构造 SheetClose 的属性对象。 转交给 SheetPrimitive.Close 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 SheetPrimitive.Close 为根的界面节点。
 */
function SheetClose({
  ...props
}: React.ComponentProps<typeof SheetPrimitive.Close>) {
  return <SheetPrimitive.Close data-slot='sheet-close' {...props} />
}

/**
 * 为抽屉遮罩和内容提供独立挂载容器。
 * @param props - 构造 SheetPortal 的属性对象。 转交给 SheetPrimitive.Portal 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 SheetPrimitive.Portal 为根的界面节点。
 */
function SheetPortal({
  ...props
}: React.ComponentProps<typeof SheetPrimitive.Portal>) {
  return <SheetPrimitive.Portal data-slot='sheet-portal' {...props} />
}

/**
 * 在抽屉打开时覆盖背景并显示遮罩过渡。
 * @param props - 构造 SheetOverlay 的属性对象。 转交给 SheetPrimitive.Overlay 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 SheetPrimitive.Overlay 为根的界面节点。
 */
function SheetOverlay({
  className,
  ...props
}: React.ComponentProps<typeof SheetPrimitive.Overlay>) {
  return (
    <SheetPrimitive.Overlay
      data-slot='sheet-overlay'
      className={cn(
        'fixed inset-0 z-50 bg-black/50 data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=open]:animate-in data-[state=open]:fade-in-0',
        className
      )}
      {...props}
    />
  )
}

/**
 * 在指定边缘显示抽屉面板，组合遮罩、内容与关闭操作。
 * @param props - 构造 SheetContent 的属性对象。 转交给 SheetPrimitive.Content 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @param props.side - 面板从视口的哪一侧显示，默认 'right'。
 * @returns 以 SheetPortal 为根的界面节点。
 */
function SheetContent({
  className,
  children,
  side = 'right',
  ...props
}: React.ComponentProps<typeof SheetPrimitive.Content> & {
  side?: 'top' | 'right' | 'bottom' | 'left'
}) {
  return (
    <SheetPortal>
      <SheetOverlay />
      <SheetPrimitive.Content
        data-slot='sheet-content'
        className={cn(
          'fixed z-50 flex flex-col gap-4 bg-background shadow-lg transition ease-in-out data-[state=closed]:animate-out data-[state=closed]:duration-300 data-[state=open]:animate-in data-[state=open]:duration-500',
          side === 'right' &&
            'inset-y-0 inset-e-0 h-full w-3/4 border-s data-[state=closed]:slide-out-to-end data-[state=open]:slide-in-from-end sm:max-w-sm',
          side === 'left' &&
            'inset-y-0 inset-s-0 h-full w-3/4 border-e data-[state=closed]:slide-out-to-start data-[state=open]:slide-in-from-start sm:max-w-sm',
          side === 'top' &&
            'inset-x-0 top-0 h-auto border-b data-[state=closed]:slide-out-to-top data-[state=open]:slide-in-from-top',
          side === 'bottom' &&
            'inset-x-0 bottom-0 h-auto border-t data-[state=closed]:slide-out-to-bottom data-[state=open]:slide-in-from-bottom',
          className
        )}
        {...props}
      >
        {children}
        <SheetPrimitive.Close className='absolute inset-e-4 top-4 rounded-xs opacity-70 ring-offset-background transition-opacity hover:opacity-100 focus:ring-2 focus:ring-ring focus:ring-offset-2 focus:outline-hidden disabled:pointer-events-none data-[state=open]:bg-secondary'>
          <XIcon className='size-4' />
          <span className='sr-only'>Close</span>
        </SheetPrimitive.Close>
      </SheetPrimitive.Content>
    </SheetPortal>
  )
}

/**
 * 在抽屉顶部排列标题及说明。
 * @param props - 构造 SheetHeader 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function SheetHeader({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='sheet-header'
      className={cn('flex flex-col gap-1.5 p-4', className)}
      {...props}
    />
  )
}

/**
 * 将抽屉操作区域推至底部并保留操作间距。
 * @param props - 构造 SheetFooter 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function SheetFooter({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='sheet-footer'
      className={cn('mt-auto flex flex-col gap-2 p-4', className)}
      {...props}
    />
  )
}

/**
 * 提供抽屉的可访问名称并设置标题样式。
 * @param props - 构造 SheetTitle 的属性对象。 转交给 SheetPrimitive.Title 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 SheetPrimitive.Title 为根的界面节点。
 */
function SheetTitle({
  className,
  ...props
}: React.ComponentProps<typeof SheetPrimitive.Title>) {
  return (
    <SheetPrimitive.Title
      data-slot='sheet-title'
      className={cn('font-semibold text-foreground', className)}
      {...props}
    />
  )
}

/**
 * 为抽屉提供可被辅助技术读取的说明文本。
 * @param props - 构造 SheetDescription 的属性对象。 转交给 SheetPrimitive.Description 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 SheetPrimitive.Description 为根的界面节点。
 */
function SheetDescription({
  className,
  ...props
}: React.ComponentProps<typeof SheetPrimitive.Description>) {
  return (
    <SheetPrimitive.Description
      data-slot='sheet-description'
      className={cn('text-sm text-muted-foreground', className)}
      {...props}
    />
  )
}

export {
  Sheet,
  SheetTrigger,
  SheetClose,
  SheetContent,
  SheetHeader,
  SheetFooter,
  SheetTitle,
  SheetDescription,
}
