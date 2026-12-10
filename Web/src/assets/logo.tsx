// 将应用标识封装为可复用的 SVG 组件。
import { type SVGProps } from 'react'
import { cn } from '@/lib/utils'

/**
 * 绘制控制台标识的 SVG，允许调用方设置展示尺寸及可访问属性。
 * @param props - 构造 Logo 的属性对象。 转交给 svg 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 svg 为根的界面节点。
 */
export function Logo({ className, ...props }: SVGProps<SVGSVGElement>) {
  return (
    <svg
      id='shadcn-admin-logo'
      viewBox='0 0 24 24'
      xmlns='http://www.w3.org/2000/svg'
      height='24'
      width='24'
      fill='none'
      stroke='currentColor'
      strokeWidth='2'
      strokeLinecap='round'
      strokeLinejoin='round'
      className={cn('size-6', className)}
      {...props}
    >
      <title>Shadcn-Admin</title>
      <path d='M15 6v12a3 3 0 1 0 3-3H6a3 3 0 1 0 3 3V6a3 3 0 1 0-3 3h12a3 3 0 1 0-3-3' />
    </svg>
  )
}
