// 为表格头、表体、行和单元格提供一致的结构与样式。
import * as React from 'react'
import { cn } from '@/lib/utils'

/**
 * 在横向滚动容器内呈现语义化表格，窄屏也可查看宽列。
 * @param props - 构造 Table 的属性对象。 转交给 table 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 div 为根的界面节点。
 */
function Table({ className, ...props }: React.ComponentProps<'table'>) {
  return (
    <div
      data-slot='table-container'
      className='relative w-full overflow-x-auto rounded-md border'
    >
      <table
        data-slot='table'
        className={cn('w-full caption-bottom text-sm', className)}
        {...props}
      />
    </div>
  )
}

/**
 * 建立表头行分组，并提供行边框样式。
 * @param props - 构造 TableHeader 的属性对象。 转交给 thead 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 thead 为根的界面节点。
 */
function TableHeader({ className, ...props }: React.ComponentProps<'thead'>) {
  return (
    <thead
      data-slot='table-header'
      className={cn('[&_tr]:border-b', className)}
      {...props}
    />
  )
}

/**
 * 建立表体行分组，去除最后一行的额外边框。
 * @param props - 构造 TableBody 的属性对象。 转交给 tbody 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 tbody 为根的界面节点。
 */
function TableBody({ className, ...props }: React.ComponentProps<'tbody'>) {
  return (
    <tbody
      data-slot='table-body'
      className={cn('[&_tr:last-child]:border-0', className)}
      {...props}
    />
  )
}

/**
 * 呈现带背景区分的表尾行分组，适用于合计信息。
 * @param props - 构造 TableFooter 的属性对象。 传给底层组件的其余属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 tfoot 为根的界面节点。
 */
function TableFooter({ className, ...props }: React.ComponentProps<'tfoot'>) {
  return (
    <tfoot
      data-slot='table-footer'
      className={cn(
        'border-t bg-muted/50 font-medium [&>tr]:last:border-b-0',
        className
      )}
      {...props}
    />
  )
}

/**
 * 渲染表格行，支持悬停及选中状态样式。
 * @param props - 构造 TableRow 的属性对象。 转交给 tr 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 tr 为根的界面节点。
 */
function TableRow({ className, ...props }: React.ComponentProps<'tr'>) {
  return (
    <tr
      data-slot='table-row'
      className={cn(
        'border-b transition-colors hover:bg-muted/50 data-[state=selected]:bg-muted',
        className
      )}
      {...props}
    />
  )
}

/**
 * 渲染表头单元格，按阅读方向对齐标题内容。
 * @param props - 构造 TableHead 的属性对象。 转交给 th 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 th 为根的界面节点。
 */
function TableHead({ className, ...props }: React.ComponentProps<'th'>) {
  return (
    <th
      data-slot='table-head'
      className={cn(
        'h-10 px-2 text-start align-middle font-medium whitespace-nowrap text-foreground *:[[role=checkbox]]:translate-y-0.5',
        className
      )}
      {...props}
    />
  )
}

/**
 * 渲染数据单元格，应用表格间距和垂直对齐样式。
 * @param props - 构造 TableCell 的属性对象。 转交给 td 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 td 为根的界面节点。
 */
function TableCell({ className, ...props }: React.ComponentProps<'td'>) {
  return (
    <td
      data-slot='table-cell'
      className={cn(
        'p-2 align-middle whitespace-nowrap *:[[role=checkbox]]:translate-y-0.5',
        className
      )}
      {...props}
    />
  )
}

/**
 * 输出与表格关联的说明标题。
 * @param props - 构造 TableCaption 的属性对象。 转交给 caption 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 以 caption 为根的界面节点。
 */
function TableCaption({
  className,
  ...props
}: React.ComponentProps<'caption'>) {
  return (
    <caption
      data-slot='table-caption'
      className={cn('mt-4 text-sm text-muted-foreground', className)}
      {...props}
    />
  )
}

export {
  Table,
  TableHeader,
  TableBody,
  TableFooter,
  TableHead,
  TableRow,
  TableCell,
  TableCaption,
}
