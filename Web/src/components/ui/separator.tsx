// 用分隔线在相邻内容之间建立视觉边界。
import * as React from 'react'
import * as SeparatorPrimitive from '@radix-ui/react-separator'
import { cn } from '@/lib/utils'

/**
 * 按方向渲染分隔线，可选择纯装饰或提供分隔语义。
 * @param props - 构造 Separator 的属性对象。 转交给 SeparatorPrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.orientation - 分隔线的方向，默认 'horizontal'。
 * @param props.decorative - 是否仅作装饰并向辅助技术隐藏分隔语义，默认 true。
 * @returns 以 SeparatorPrimitive.Root 为根的界面节点。
 */
function Separator({
  className,
  orientation = 'horizontal',
  decorative = true,
  ...props
}: React.ComponentProps<typeof SeparatorPrimitive.Root>) {
  return (
    <SeparatorPrimitive.Root
      data-slot='separator'
      decorative={decorative}
      orientation={orientation}
      className={cn(
        'shrink-0 bg-border data-[orientation=horizontal]:h-px data-[orientation=horizontal]:w-full data-[orientation=vertical]:w-px',
        className
      )}
      {...props}
    />
  )
}

export { Separator }
