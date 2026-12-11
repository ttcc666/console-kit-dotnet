// 处理账号密码登录校验、提交状态与外部身份入口。
import { Globe, Loader2, LogIn, MessageCircle } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Separator } from '@/components/ui/separator';
import { cn } from '@/lib/utils';
import { useSchemaForm } from '@/shared/forms/useSchemaForm';
import type { Translator } from '@/shared/workspace-context';
import { createLoginSchema, type LoginInput, type SessionOptions } from './api';
import { PasswordInput } from './password-input';

type UserAuthFormProps = {
  login: (input: LoginInput) => Promise<void>;
  t: Translator;
  runtimeOptions: Partial<SessionOptions>;
  pending: boolean;
  setReset: (reset: boolean) => void;
  oidc?: boolean;
  wechatOAuth?: boolean;
  className?: string;
};

/**
 * 渲染邮箱与密码登录表单，并在启用外部登录方式时展示分割线与第三方登录按钮。
 */
export function UserAuthForm({
  login,
  t,
  runtimeOptions,
  pending,
  setReset,
  oidc,
  wechatOAuth,
  className,
}: UserAuthFormProps) {
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useSchemaForm(createLoginSchema(t), { email: '', password: '' });

  return (
    <div className={cn('grid gap-4', className)}>
      <form onSubmit={handleSubmit(login)} noValidate className="flex flex-col gap-3">
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="login-email" className={cn('!my-0', errors.email && 'text-destructive')}>
            {t('auth.email')}
          </Label>
          <Input
            id="login-email"
            {...register('email')}
            type="email"
            placeholder={t('auth.email_placeholder')}
            aria-invalid={!!errors.email}
            aria-describedby={errors.email ? 'login-email-error' : undefined}
            autoComplete="username"
          />
          {errors.email && (
            <p id="login-email-error" role="alert" className="text-[0.8rem] font-medium text-destructive">
              {errors.email.message}
            </p>
          )}
        </div>

        <div className="flex flex-col gap-1.5">
          <div className="flex items-center justify-between gap-2">
            <Label htmlFor="login-password" className={cn('!my-0', errors.password && 'text-destructive')}>
              {t('auth.password')}
            </Label>
            <Button
              type="button"
              variant="link"
              size="sm"
              className="h-auto p-0 text-sm font-medium text-muted-foreground hover:text-primary hover:no-underline"
              onClick={() => setReset(true)}
            >
              {t('auth.forgot_password')}
            </Button>
          </div>
          <PasswordInput
            id="login-password"
            {...register('password')}
            placeholder="********"
            maxLength={runtimeOptions.passwordMaxLength}
            aria-invalid={!!errors.password}
            aria-describedby={errors.password ? 'login-password-error' : undefined}
            autoComplete="current-password"
            showLabel={t('auth.show_password')}
            hideLabel={t('auth.hide_password')}
          />
          {errors.password && (
            <p id="login-password-error" role="alert" className="text-[0.8rem] font-medium text-destructive">
              {errors.password.message}
            </p>
          )}
        </div>

        <Button className="mt-2 w-full" disabled={pending}>
          {pending ? (
            <Loader2 className="animate-spin" data-icon="inline-start" aria-hidden="true" />
          ) : (
            <LogIn data-icon="inline-start" aria-hidden="true" />
          )}
          {t('auth.login')}
        </Button>
      </form>

      {(oidc || wechatOAuth) && (
        <>
          <div className="relative my-2">
            <div className="absolute inset-0 flex items-center">
              <Separator />
            </div>
            <div className="relative flex justify-center text-xs uppercase">
              <span className="bg-background px-2 text-muted-foreground">{t('auth.or_continue_with')}</span>
            </div>
          </div>
          <div className={cn('grid gap-2', oidc && wechatOAuth ? 'grid-cols-2' : 'grid-cols-1')}>
            {oidc && (
              <Button variant="outline" type="button" asChild>
                <a href="/api/oidc">
                  <Globe data-icon="inline-start" aria-hidden="true" />
                  {t('auth.sso')}
                </a>
              </Button>
            )}
            {wechatOAuth && (
              <Button variant="outline" type="button" asChild>
                <a href="/api/wechat/oauth/login">
                  <MessageCircle data-icon="inline-start" aria-hidden="true" />
                  {t('auth.wechat_login')}
                </a>
              </Button>
            )}
          </div>
        </>
      )}
    </div>
  );
}
