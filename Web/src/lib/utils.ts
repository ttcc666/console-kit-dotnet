// 集中提供样式类合并、分页页码和名称缩写等展示工具。
import { type ClassValue, clsx } from 'clsx'
import { twMerge } from 'tailwind-merge'

/**
 * 先按 clsx 规则合并条件类名，再消除相冲突的 Tailwind 类。
 * @param inputs - clsx 接受的条件类名、数组或对象。
 * @returns 可直接传给 className 的字符串。
 */
export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs))
}

/**
 * 等待定时器到期，期间不阻塞事件循环。
 * @param ms - 延迟毫秒数，默认 1000。
 * @returns 延迟结束后完成的 Promise。
 */
export function sleep(ms: number = 1000) {
  return new Promise((resolve) => setTimeout(resolve, ms))
}

/**
 * 为当前页构造分页导航，页数较大时用省略标记表示中间省略的页面。
 * @param currentPage - 从 1 开始的当前页码。
 * @param totalPages - 可访问的总页数。
 * @returns 按显示顺序排列的页码和省略标记。
 */
export function getPageNumbers(currentPage: number, totalPages: number) {
  const maxVisiblePages = 5 // Maximum number of page buttons to show
  const rangeWithDots: Array<number | string> = []

  if (totalPages <= maxVisiblePages) {
    // If total pages is 5 or less, show all pages
    for (let i = 1; i <= totalPages; i++) {
      rangeWithDots.push(i)
    }
  } else {
    // Always show first page
    rangeWithDots.push(1)

    if (currentPage <= 3) {
      // Near the beginning: [1] [2] [3] [4] ... [10]
      for (let i = 2; i <= 4; i++) {
        rangeWithDots.push(i)
      }
      rangeWithDots.push('...', totalPages)
    } else if (currentPage >= totalPages - 2) {
      // Near the end: [1] ... [7] [8] [9] [10]
      rangeWithDots.push('...')
      for (let i = totalPages - 3; i <= totalPages; i++) {
        rangeWithDots.push(i)
      }
    } else {
      // In the middle: [1] ... [4] [5] [6] ... [10]
      rangeWithDots.push('...')
      for (let i = currentPage - 1; i <= currentPage + 1; i++) {
        rangeWithDots.push(i)
      }
      rangeWithDots.push('...', totalPages)
    }
  }

  return rangeWithDots
}

/**
 * 从显示名生成头像缩写，空名称使用问号。
 * @param displayName - 用于提取头像缩写的显示名。
 * @returns 单词取开头最多两个字符，多词取首尾词的首字符并转为大写。
 */
export function getDisplayNameInitials(displayName: string): string {
  const parts = displayName.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return '?'
  if (parts.length === 1) {
    return parts[0].slice(0, 2).toUpperCase()
  }
  const first = parts[0][0] ?? ''
  const last = parts[parts.length - 1]?.[0] ?? ''
  return (first + last).toUpperCase()
}
