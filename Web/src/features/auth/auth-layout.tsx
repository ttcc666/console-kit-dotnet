// 为登录和凭据恢复页面提供分栏外层布局。
import { Logo } from '@/assets/logo';
import type { Translator } from '@/shared/workspace-context';
import { AuthPreview } from './auth-preview';

type AuthLayoutProps = {
  children: React.ReactNode;
  t: Translator;
};

/**
 * 在大屏下以左右分栏呈现品牌表单与控制台预览，窄屏下居中显示表单区域。
 * @param props - 由调用方提供的组件参数。
 * @param props.children - 放置在表单区域中的子内容。
 * @param props.t - 用于读取产品名称和预览文案的翻译函数。
 * @returns 传给 React 渲染的界面内容。
 */
export function AuthLayout({ children, t }: AuthLayoutProps) {
  return (
    <div className="relative grid min-h-svh flex-col items-center justify-center bg-background lg:max-w-none lg:grid-cols-2 lg:px-0">
      <div className="flex h-full w-full items-center justify-center px-4 py-12 sm:px-8 lg:p-8">
        <div className="mx-auto flex w-full min-w-0 max-w-[23.5rem] flex-col justify-center gap-4">
          <div className="mb-2 flex items-center justify-center gap-2">
            <Logo />
            <span className="text-xl font-medium tracking-tight">{t('auth.product_name')}</span>
          </div>
          {children}
        </div>
      </div>

      <div className="relative hidden h-full overflow-hidden bg-muted lg:block">
        <AuthPreview t={t} />
      </div>
    </div>
  );
}
