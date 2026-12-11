// 将字节数格式化为界面可读的文件大小。
export const currentLocale = () => document.documentElement.lang || 'zh-CN';
/**
 * 按 1024 换算字节数，最高使用 TiB 级单位。
 * @param value - 可转换为字节数的值。
 * @returns 带单位的本地化数值，无有效数值时返回占位符。
 */
export function bytes(value: number | string | null | undefined, locale = currentLocale()) {
  if (value == null || !Number.isFinite(Number(value))) return '—';
  let n = Number(value),
    u = 0;
  while (Math.abs(n) >= 1024 && u < 4) {
    n /= 1024;
    u++;
  }
  return (
    new Intl.NumberFormat(locale, { maximumFractionDigits: u ? 1 : 0 }).format(n) +
    ' ' +
    ['B', 'KiB', 'MiB', 'GiB', 'TiB'][u]
  );
}
