// 为登录和凭据恢复页面提供共用的外层布局。
import type { Translator } from '@/shared/workspace-context';
import { Logo } from '@/assets/logo';

type AuthLayoutProps = {
  children: React.ReactNode;
  t: Translator;
};

/**
 * 将认证界面置于居中的内容区域，供登录和凭据恢复页面共用。
 * @param props - 由调用方提供的组件参数。
 * @param props.children - 放置在布局或面板中的子内容。
 * @returns 传给 React 渲染的界面内容。
 */
export function AuthLayout({ children, t }: AuthLayoutProps) {
  return (
    <div className="grid min-h-svh place-items-center bg-muted/30 px-4 py-16">
      <div className="flex w-full min-w-0 max-w-[25rem] flex-col gap-2">
        <div className="mb-4 flex items-center justify-center">
          <Logo className="me-2" />
          <span className="text-xl font-medium">{t('auth.product_name')}</span>
        </div>
        {children}
      </div>
    </div>
  );
}
