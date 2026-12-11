// 处理登录和密码重置表单的提交、错误与后续导航。
import { ArrowLeft, ArrowRight, Globe, KeyRound, LogIn, MessageCircle } from 'lucide-react';
import type { FormEventHandler } from 'react';
import type { Translator } from '@/shared/workspace-context';
import { useSchemaForm } from '@/shared/forms/useSchemaForm';
import { createLoginSchema, type LoginInput, type SessionOptions } from './api';
import { Card, CardHeader, CardTitle, CardDescription, CardContent } from '@/components/ui/card';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';

/**
 * 根据是否持有重置令牌切换邮箱申请表单和新密码表单。
 * @param props - 由调用方提供的组件参数。
 * @param props.doReset - 处理重置申请或确认提交的函数。
 * @param props.resetToken - 从凭据链接解析的密码重置令牌。
 * @param props.runtimeOptions - 服务端会话配置，包含密码策略或可用登录方式。
 * @param props.pending - 是否已有提交正在处理，用于禁用重复操作。
 * @param props.clearTokens - 清理一次性令牌并退出当前凭据操作。
 * @returns 传给 React 渲染的界面内容。
 */
export function ResetScreen({
  t,
  doReset,
  resetToken,
  runtimeOptions,
  pending,
  clearTokens,
}: {
  t: Translator;
  doReset: FormEventHandler<HTMLFormElement>;
  resetToken: string | null;
  runtimeOptions: Partial<SessionOptions>;
  pending: boolean;
  clearTokens: () => void;
}) {
  return (
    <section className="panel narrow">
      <h1>{t('auth.reset_password')}</h1>
      <form onSubmit={doReset}>
        {resetToken ? (
          <Label>
            {t('auth.new_password')}
            <Input
              name="password"
              type="password"
              minLength={runtimeOptions.passwordMinLength}
              maxLength={runtimeOptions.passwordMaxLength}
              required
              autoComplete="new-password"
            />
          </Label>
        ) : (
          <Label>
            {t('auth.email')}
            <Input name="email" type="email" required />
          </Label>
        )}
        <div className="flex flex-wrap gap-3">
          <Button disabled={pending}>
            {t('auth.continue')}
            <ArrowRight data-icon="inline-end" aria-hidden="true" />
          </Button>
          <Button type="button" variant="outline" onClick={clearTokens}>
            <ArrowLeft data-icon="inline-start" aria-hidden="true" />
            {t('auth.back')}
          </Button>
        </div>
      </form>
    </section>
  );
}

/**
 * 校验邮箱与密码输入，并按服务配置显示外部身份入口和密码恢复操作。
 * @param props - 由调用方提供的组件参数。
 * @param props.login - 提交账号凭据并加载会话的操作。
 * @param props.t - 按键取得当前语言文本，缺失时使用传入的回退文案。
 * @param props.runtimeOptions - 服务端会话配置，包含密码策略或可用登录方式。
 * @param props.pending - 是否已有提交正在处理，用于禁用重复操作。
 * @param props.setReset - 切换到密码恢复表单。
 * @param props.oidc - 是否显示外部 OIDC 登录入口。
 * @param props.wechatOAuth - 是否显示微信网页登录入口。
 * @returns 传给 React 渲染的界面内容。
 */
export function LoginScreen({
  login,
  t,
  runtimeOptions,
  pending,
  setReset,
  oidc,
  wechatOAuth,
}: {
  login: (input: LoginInput) => Promise<void>;
  t: Translator;
  runtimeOptions: Partial<SessionOptions>;
  pending: boolean;
  setReset: (reset: boolean) => void;
  oidc?: boolean;
  wechatOAuth?: boolean;
}) {
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useSchemaForm(createLoginSchema(t), { email: '', password: '' });

  return (
    <Card className="w-full min-w-0">
      <CardHeader>
        <CardTitle>
          <h1 className="!my-0 !text-2xl">{t('auth.login')}</h1>
        </CardTitle>
        <CardDescription>{t('auth.login.description')}</CardDescription>
      </CardHeader>
      <CardContent>
        <form onSubmit={handleSubmit(login)} noValidate>
          <Label htmlFor="login-email">{t('auth.email')}</Label>
          <Input
            id="login-email"
            {...register('email')}
            type="email"
            aria-invalid={!!errors.email}
            aria-describedby={errors.email ? 'login-email-error' : undefined}
            autoComplete="username"
          />
          {errors.email && (
            <p id="login-email-error" role="alert" className="text-sm text-destructive">
              {errors.email.message}
            </p>
          )}
          <Label htmlFor="login-password">{t('auth.password')}</Label>
          <Input
            id="login-password"
            {...register('password')}
            type="password"
            maxLength={runtimeOptions.passwordMaxLength}
            aria-invalid={!!errors.password}
            aria-describedby={errors.password ? 'login-password-error' : undefined}
            autoComplete="current-password"
          />
          {errors.password && (
            <p id="login-password-error" role="alert" className="text-sm text-destructive">
              {errors.password.message}
            </p>
          )}
          <div className="mt-5 grid gap-3">
            <Button disabled={pending}>
              <LogIn data-icon="inline-start" aria-hidden="true" />
              {t('auth.login')}
            </Button>
            <Button type="button" variant="ghost" onClick={() => setReset(true)}>
              <KeyRound data-icon="inline-start" aria-hidden="true" />
              {t('auth.forgot_password')}
            </Button>
          </div>
        </form>
        {(oidc || wechatOAuth) && (
          <div className="mt-3 flex flex-wrap gap-3">
            {oidc && (
              <Button variant="outline" asChild>
                <a href="/api/oidc">
                  <Globe data-icon="inline-start" aria-hidden="true" />
                  {t('auth.sso')}
                </a>
              </Button>
            )}
            {wechatOAuth && (
              <Button variant="outline" asChild>
                <a href="/api/wechat/oauth/login">
                  <MessageCircle data-icon="inline-start" aria-hidden="true" />
                  {t('auth.wechat_login')}
                </a>
              </Button>
            )}
          </div>
        )}
      </CardContent>
    </Card>
  );
}
