// 提供卡片标题、描述、内容与操作区域的布局组件。
import * as React from 'react'
import { cn } from '@/lib/utils'

/**
 * 创建带边框和背景的纵向卡片，供头部、正文及页脚组合。
 * @param props - 构造 Card 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function Card({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='card'
      className={cn(
        'flex flex-col gap-6 rounded-xl border bg-card py-6 text-card-foreground shadow-sm',
        className
      )}
      {...props}
    />
  )
}

/**
 * 使用网格放置卡片标题、说明和可选的右侧操作。
 * @param props - 构造 CardHeader 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function CardHeader({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='card-header'
      className={cn(
        '@container/card-header grid auto-rows-min grid-rows-[auto_auto] items-start gap-1.5 px-6 has-data-[slot=card-action]:grid-cols-[1fr_auto] [.border-b]:pb-6',
        className
      )}
      {...props}
    />
  )
}

/**
 * 呈现卡片标题的字重和行高，供 CardHeader 排版。
 * @param props - 构造 CardTitle 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function CardTitle({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='card-title'
      className={cn('leading-none font-semibold', className)}
      {...props}
    />
  )
}

/**
 * 在卡片头部展示次要说明文字。
 * @param props - 构造 CardDescription 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function CardDescription({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='card-description'
      className={cn('text-sm text-muted-foreground', className)}
      {...props}
    />
  )
}

/**
 * 将操作元素放在卡片头部第二列，跨越标题与说明两行。
 * @param props - 构造 CardAction 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function CardAction({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='card-action'
      className={cn(
        'col-start-2 row-span-2 row-start-1 self-start justify-self-end',
        className
      )}
      {...props}
    />
  )
}

/**
 * 给卡片正文设置与头尾一致的水平留白。
 * @param props - 构造 CardContent 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function CardContent({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='card-content'
      className={cn('px-6', className)}
      {...props}
    />
  )
}

/**
 * 在卡片底部横向排列操作或补充信息。
 * @param props - 构造 CardFooter 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function CardFooter({ className, ...props }: React.ComponentProps<'div'>) {
  return (
    <div
      data-slot='card-footer'
      className={cn('flex items-center px-6 [.border-t]:pt-6', className)}
      {...props}
    />
  )
}

export {
  Card,
  CardHeader,
  CardFooter,
  CardTitle,
  CardAction,
  CardDescription,
  CardContent,
}
