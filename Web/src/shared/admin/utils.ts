export const esc = encodeURIComponent;

/**
 * 检查接口字段是否为数组，供动态列表进行遍历。
 * @typeParam T - 数组元素的预期类型。
 * @param value - 待检查的接口字段。
 * @returns 原数组，其他输入返回空数组。
 */
export function asArray<T = unknown>(value: unknown): T[] {
  return Array.isArray(value) ? value : [];
}

/**
 * 格式化管理页面时间戳，识别秒、毫秒和可解析的日期字符串。
 * @param value - Unix 秒、毫秒值或可解析的时间字符串。
 * @returns 本地时间文本，无可显示时间时返回占位符。
 */
export function timestamp(
  value: number | string | null | undefined,
  locale = document.documentElement.lang || 'zh-CN',
) {
  if (value === null || value === undefined || value === '') return '—';
  const n =
    typeof value === 'number'
      ? value
      : typeof value === 'string' && /^\d+$/.test(value)
        ? Number(value)
        : NaN;
  const time = Number.isFinite(n) ? new Date(n < 100000000000 ? n * 1000 : n) : new Date(value);
  return Number.isNaN(time.valueOf())
    ? '—'
    : new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short' }).format(time);
}
