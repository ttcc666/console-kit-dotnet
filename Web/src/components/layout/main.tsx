// 约定主内容区域的宽度、间距和无障碍跳转目标。
import { cn } from '@/lib/utils'

type MainProps = React.HTMLAttributes<HTMLElement> & {
  fixed?: boolean
  fluid?: boolean
  ref?: React.Ref<HTMLElement>
}

/**
 * 组合固定高度与流式宽度配置，形成主内容区域。
 * @param props - 构造 Main 的属性对象。 转交给 main 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.fixed - 是否采用固定布局。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.fluid - 是否允许主内容占满可用宽度。
 * @returns 以 main 为根的界面节点。
 */
export function Main({ fixed, className, fluid, ...props }: MainProps) {
  return (
    <main
      data-layout={fixed ? 'fixed' : 'auto'}
      className={cn(
        'px-4 py-6',

        // If layout is fixed, make the main container flex and grow
        fixed && 'flex grow flex-col overflow-hidden',

        // If layout is not fluid, set the max-width
        !fluid &&
          '@7xl/content:mx-auto @7xl/content:w-full @7xl/content:max-w-7xl',
        className
      )}
      {...props}
    />
  )
}
