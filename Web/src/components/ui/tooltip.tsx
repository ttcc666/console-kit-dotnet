'use client'
// 将悬浮提示的触发元素与提示内容关联。

import * as React from 'react'
import * as TooltipPrimitive from '@radix-ui/react-tooltip'
import { cn } from '@/lib/utils'

/**
 * 配置提示浮层的开启延迟并共享给后代控件。
 * @param props - 构造 TooltipProvider 的属性对象。 转交给 TooltipPrimitive.Provider 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.delayDuration - 从悬停到显示提示的延迟毫秒数，默认 0。
 * @returns 以 TooltipPrimitive.Provider 为根的界面节点。
 */
function TooltipProvider({
  delayDuration = 0,
  ...props
}: React.ComponentProps<typeof TooltipPrimitive.Provider>) {
  return (
    <TooltipPrimitive.Provider
      data-slot='tooltip-provider'
      delayDuration={delayDuration}
      {...props}
    />
  )
}

/**
 * 把单个提示的触发器与内容关联，置于提示提供方之下。
 * @param props - 构造 Tooltip 的属性对象。 转交给 TooltipPrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 TooltipProvider 为根的界面节点。
 */
function Tooltip({
  ...props
}: React.ComponentProps<typeof TooltipPrimitive.Root>) {
  return (
    <TooltipProvider>
      <TooltipPrimitive.Root data-slot='tooltip' {...props} />
    </TooltipProvider>
  )
}

/**
 * 将子元素注册为悬浮或键盘聚焦时的提示触发器。
 * @param props - 构造 TooltipTrigger 的属性对象。 转交给 TooltipPrimitive.Trigger 的其余属性，包括该元素支持的事件与可访问性属性。
 * @returns 以 TooltipPrimitive.Trigger 为根的界面节点。
 */
function TooltipTrigger({
  ...props
}: React.ComponentProps<typeof TooltipPrimitive.Trigger>) {
  return <TooltipPrimitive.Trigger data-slot='tooltip-trigger' {...props} />
}

/**
 * 将带箭头的提示面板渲染到 portal，按触发器边缘和偏移值排列。
 * @param props - 构造 TooltipContent 的属性对象。 转交给 TooltipPrimitive.Content 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.sideOffset - 浮层与触发元素之间的间距，单位为像素，默认 0。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 TooltipPrimitive.Portal 为根的界面节点。
 */
function TooltipContent({
  className,
  sideOffset = 0,
  children,
  ...props
}: React.ComponentProps<typeof TooltipPrimitive.Content>) {
  return (
    <TooltipPrimitive.Portal>
      <TooltipPrimitive.Content
        data-slot='tooltip-content'
        sideOffset={sideOffset}
        className={cn(
          'z-50 w-fit origin-(--radix-tooltip-content-transform-origin) animate-in rounded-md bg-primary px-3 py-1.5 text-xs text-balance text-primary-foreground fade-in-0 zoom-in-95 data-[side=bottom]:slide-in-from-top-2 data-[side=left]:slide-in-from-right-2 data-[side=right]:slide-in-from-left-2 data-[side=top]:slide-in-from-bottom-2 data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=closed]:zoom-out-95',
          className
        )}
        {...props}
      >
        {children}
        <TooltipPrimitive.Arrow className='z-50 size-2.5 translate-y-[calc(-50%-2px)] rotate-45 rounded-[2px] bg-primary fill-primary' />
      </TooltipPrimitive.Content>
    </TooltipPrimitive.Portal>
  )
}

export { Tooltip, TooltipTrigger, TooltipContent, TooltipProvider }
