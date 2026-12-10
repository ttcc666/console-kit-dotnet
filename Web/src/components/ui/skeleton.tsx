// 为数据尚未加载的区域提供占位轮廓。
import { cn } from '@/lib/utils'

/**
 * 渲染带脉冲动画的占位块，由调用方决定宽高。
 * @param props - 构造 Skeleton 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function Skeleton({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='skeleton'
      className={cn('animate-pulse rounded-md bg-accent', className)}
      {...props}
    />
  )
}

export { Skeleton }
