// 根据选定主题或系统偏好更新页面配色。
import { createContext, useContext, useEffect, useState, useMemo } from 'react'
import { getCookie, setCookie, removeCookie } from '@/lib/cookies'

type Theme = 'dark' | 'light' | 'system'
type ResolvedTheme = Exclude<Theme, 'system'>

const DEFAULT_THEME = 'system'
const THEME_COOKIE_NAME = 'vite-ui-theme'
const THEME_COOKIE_MAX_AGE = 60 * 60 * 24 * 365 // 1 year

type ThemeProviderProps = {
  children: React.ReactNode
  defaultTheme?: Theme
  storageKey?: string
}

type ThemeProviderState = {
  defaultTheme: Theme
  resolvedTheme: ResolvedTheme
  theme: Theme
  setTheme: (theme: Theme) => void
  resetTheme: () => void
}

const initialState: ThemeProviderState = {
  defaultTheme: DEFAULT_THEME,
  resolvedTheme: 'light',
  theme: DEFAULT_THEME,
  /**
   * 提供上下文初始状态的空操作；真实的偏好更新由 Provider 安装。
   * @returns 固定返回 null。
   */
  setTheme: () => null,
  /**
   * 提供上下文初始状态的空操作；真实的偏好更新由 Provider 安装。
   * @returns 固定返回 null。
   */
  resetTheme: () => null,
}

const ThemeContext = createContext<ThemeProviderState>(initialState)

/**
 * 从 Cookie 恢复主题，在跟随系统的模式下监听色彩偏好变化并更新根元素样式。
 * @param props - 构造 ThemeProvider 的属性对象。 转交给 ThemeContext 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @param props.defaultTheme - 尚未保存选择时的默认主题模式，默认 DEFAULT_THEME。
 * @param props.storageKey - 保存主题偏好的 Cookie 名称，默认 THEME_COOKIE_NAME。
 * @returns 以 ThemeContext 为根的界面节点。
 */
export function ThemeProvider({
  children,
  defaultTheme = DEFAULT_THEME,
  storageKey = THEME_COOKIE_NAME,
  ...props
}: ThemeProviderProps) {
  const [theme, _setTheme] = useState<Theme>(
    () => (getCookie(storageKey) as Theme) || defaultTheme
  )

  // Optimized: Memoize the resolved theme calculation to prevent unnecessary re-computations
  const resolvedTheme = useMemo((): ResolvedTheme => {
    if (theme === 'system') {
      return window.matchMedia('(prefers-color-scheme: dark)').matches
        ? 'dark'
        : 'light'
    }
    return theme as ResolvedTheme
  }, [theme])

  useEffect(() => {
    const root = window.document.documentElement
    const mediaQuery = window.matchMedia('(prefers-color-scheme: dark)')

    /**
     * 移除根元素上已有的明暗主题类，再添加本次解析出的主题类。
     * @param currentResolvedTheme - 已解析为 light 或 dark 的实际主题。
     */
    const applyTheme = (currentResolvedTheme: ResolvedTheme) => {
      root.classList.remove('light', 'dark') // Remove existing theme classes
      root.classList.add(currentResolvedTheme) // Add the new theme class
    }

    /**
     * 跟随系统时读取媒体查询结果并立即更新页面主题。
     */
    const handleChange = () => {
      if (theme === 'system') {
        const systemTheme = mediaQuery.matches ? 'dark' : 'light'
        applyTheme(systemTheme)
      }
    }

    applyTheme(resolvedTheme)

    mediaQuery.addEventListener('change', handleChange)

    return () => mediaQuery.removeEventListener('change', handleChange)
  }, [theme, resolvedTheme])

  /**
   * 持久化选择的主题模式，并更新当前主题状态。
   * @param theme - 用户选择的主题模式，可跟随系统。
   */
  const setTheme = (theme: Theme) => {
    setCookie(storageKey, theme, THEME_COOKIE_MAX_AGE)
    _setTheme(theme)
  }

  /**
   * 清除主题 Cookie 并恢复内置默认主题模式。
   */
  const resetTheme = () => {
    removeCookie(storageKey)
    _setTheme(DEFAULT_THEME)
  }

  const contextValue = {
    defaultTheme,
    resolvedTheme,
    resetTheme,
    theme,
    setTheme,
  }

  return (
    <ThemeContext value={contextValue} {...props}>
      {children}
    </ThemeContext>
  )
}

// eslint-disable-next-line react-refresh/only-export-components
/**
 * 读取当前主题、解析出的主题及更新接口。
 * @returns 主题上下文。
 */
export const useTheme = () => {
  const context = useContext(ThemeContext)

  if (!context) throw new Error('useTheme must be used within a ThemeProvider')

  return context
}
