// 向子组件提供当前文字方向和切换方法。
import { createContext, useContext, useLayoutEffect, useState, type ReactNode } from 'react'
import { getCookie, setCookie } from '@/lib/cookies'

export type Direction = 'ltr' | 'rtl'
const DirectionContext = createContext<{ dir: Direction; setDir: (dir: Direction) => void } | null>(null)

/**
 * 从布局 Cookie 恢复阅读方向，状态变更时同步文档根元素的 dir。
 * @param props - 构造 DirectionProvider 的属性对象。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 DirectionContext 为根的界面节点。
 */
export function DirectionProvider({ children }: { children: ReactNode }) {
  const [dir, update] = useState<Direction>(() => getCookie('layout_dir') === 'rtl' ? 'rtl' : 'ltr')
  useLayoutEffect(() => { document.documentElement.dir = dir }, [dir])
  /**
   * 将阅读方向写入 Cookie，并更新当前 React 上下文。
   * @param value - ltr 或 rtl 阅读方向。
   */
  function setDir(value: Direction) {
    setCookie('layout_dir', value)
    update(value)
  }
  return <DirectionContext value={{ dir, setDir }}>{children}</DirectionContext>
}

/**
 * 读取当前布局的文字方向及更新方法。
 * @returns 方向上下文。
 * @throws 缺少 DirectionProvider 时抛出错误。
 */
export function useDirection() {
  const direction = useContext(DirectionContext)
  if (!direction) throw new Error('DirectionProvider is required')
  return direction
}
