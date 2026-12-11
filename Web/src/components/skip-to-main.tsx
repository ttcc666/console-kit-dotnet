// 让键盘用户直接跳过导航进入主内容区域。
import type { Translator } from '@/shared/workspace-context';
/**
 * 提供键盘可聚焦的主内容跳转链接，获得焦点时显示。
 * @returns 以 a 为根的界面节点。
 */
export function SkipToMain({ t }: { t: Translator }) {
  return (
    <a
      className={`fixed inset-s-44 z-999 -translate-y-52 bg-primary px-4 py-2 text-sm font-medium whitespace-nowrap text-primary-foreground opacity-95 shadow-sm transition hover:bg-primary/90 focus:translate-y-3 focus:transform focus-visible:ring-1 focus-visible:ring-ring`}
      href='#content'
    >
      {t('shell.skip_to_main')}
    </a>
  )
}
