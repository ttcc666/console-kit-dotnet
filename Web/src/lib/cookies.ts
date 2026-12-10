// 统一读写和移除存放在浏览器 Cookie 中的界面偏好。
/**
 * Cookie utility functions using manual document.cookie approach
 * Replaces js-cookie dependency for better consistency
 */

const DEFAULT_MAX_AGE = 60 * 60 * 24 * 7 // 7 days

/**
 * 从浏览器 Cookie 字符串中读取指定名称的原始值。
 * @param name - 待查询的 Cookie 名称。
 * @returns 对应值；没有匹配项或没有 document 时为 undefined。
 */
export function getCookie(name: string): string | undefined {
  if (typeof document === 'undefined') return undefined

  const value = `; ${document.cookie}`
  const parts = value.split(`; ${name}=`)
  if (parts.length === 2) {
    const cookieValue = parts.pop()?.split(';').shift()
    return cookieValue
  }
  return undefined
}

/**
 * 把值以根路径和指定存活秒数写入浏览器 Cookie；服务端渲染时跳过写入。
 * @param name - 要写入的 Cookie 名称。
 * @param value - Cookie 中保存的原始文本。
 * @param maxAge - Cookie 的有效期，单位为秒，默认 DEFAULT_MAX_AGE。
 */
export function setCookie(
  name: string,
  value: string,
  maxAge: number = DEFAULT_MAX_AGE
): void {
  if (typeof document === 'undefined') return

  document.cookie = `${name}=${value}; path=/; max-age=${maxAge}`
}

/**
 * 将根路径下的同名 Cookie 存活时间设为零以删除偏好。
 * @param name - 要清除的 Cookie 名称。
 */
export function removeCookie(name: string): void {
  if (typeof document === 'undefined') return

  document.cookie = `${name}=; path=/; max-age=0`
}
