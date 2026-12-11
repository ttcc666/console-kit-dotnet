// 处理登录和密码重置界面的表单组合与后续导航。
import { ArrowLeft, ArrowRight } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { cn } from '@/lib/utils';
import { useSchemaForm } from '@/shared/forms/useSchemaForm';
import type { Translator } from '@/shared/workspace-context';
import {
  createResetPasswordSchema,
  createResetRequestSchema,
  type LoginInput,
  type SessionOptions,
} from './api';
import { PasswordInput } from './password-input';
import { UserAuthForm } from './user-auth-form';

function ResetRequestForm({
  t,
  onSubmit,
  pending,
  clearTokens,
}: {
  t: Translator;
  onSubmit: (data: { email: string }) => Promise<void> | void;
  pending: boolean;
  clearTokens: () => void;
}) {
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useSchemaForm(createResetRequestSchema(t), { email: '' });

  return (
    <form onSubmit={handleSubmit(onSubmit)} noValidate className="flex flex-col gap-3">
      <div className="flex flex-col gap-1.5">
        <Label htmlFor="reset-email" className={cn('!my-0', errors.email && 'text-destructive')}>
          {t('auth.email')}
        </Label>
        <Input
          id="reset-email"
          {...register('email')}
          type="email"
          placeholder={t('auth.email_placeholder')}
          aria-invalid={!!errors.email}
          aria-describedby={errors.email ? 'reset-email-error' : undefined}
          autoComplete="email"
        />
        {errors.email && (
          <p id="reset-email-error" role="alert" className="text-[0.8rem] font-medium text-destructive">
            {errors.email.message}
          </p>
        )}
      </div>
      <div className="mt-2 flex flex-col gap-2">
        <Button className="w-full" disabled={pending}>
          {t('auth.continue')}
          <ArrowRight data-icon="inline-end" aria-hidden="true" />
        </Button>
        <Button type="button" variant="outline" className="w-full" onClick={clearTokens}>
          <ArrowLeft data-icon="inline-start" aria-hidden="true" />
          {t('auth.back')}
        </Button>
      </div>
    </form>
  );
}

function ResetConfirmForm({
  t,
  onSubmit,
  runtimeOptions,
  pending,
  clearTokens,
}: {
  t: Translator;
  onSubmit: (data: { password: string }) => Promise<void> | void;
  runtimeOptions: Partial<SessionOptions>;
  pending: boolean;
  clearTokens: () => void;
}) {
  const min = runtimeOptions.passwordMinLength ?? 8;
  const max = runtimeOptions.passwordMaxLength ?? 20;
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useSchemaForm(createResetPasswordSchema(t, min, max), { password: '' });

  return (
    <form onSubmit={handleSubmit(onSubmit)} noValidate className="flex flex-col gap-3">
      <div className="flex flex-col gap-1.5">
        <Label htmlFor="reset-password" className={cn('!my-0', errors.password && 'text-destructive')}>
          {t('auth.new_password')}
        </Label>
        <PasswordInput
          id="reset-password"
          {...register('password')}
          placeholder="********"
          maxLength={runtimeOptions.passwordMaxLength}
          aria-invalid={!!errors.password}
          aria-describedby={errors.password ? 'reset-password-error' : undefined}
          autoComplete="new-password"
          showLabel={t('auth.show_password')}
          hideLabel={t('auth.hide_password')}
        />
        {errors.password && (
          <p id="reset-password-error" role="alert" className="text-[0.8rem] font-medium text-destructive">
            {errors.password.message}
          </p>
        )}
      </div>
      <div className="mt-2 flex flex-col gap-2">
        <Button className="w-full" disabled={pending}>
          {t('auth.continue')}
          <ArrowRight data-icon="inline-end" aria-hidden="true" />
        </Button>
        <Button type="button" variant="outline" className="w-full" onClick={clearTokens}>
          <ArrowLeft data-icon="inline-start" aria-hidden="true" />
          {t('auth.back')}
        </Button>
      </div>
    </form>
  );
}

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
  doReset: (data: { email?: string; password?: string }) => Promise<void> | void;
  resetToken: string | null;
  runtimeOptions: Partial<SessionOptions>;
  pending: boolean;
  clearTokens: () => void;
}) {
  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-col gap-1.5 text-start">
        <h1 className="!my-0 !text-lg !font-semibold !leading-tight !tracking-tight">
          {t('auth.reset_password')}
        </h1>
        <p className="text-sm text-muted-foreground">
          {resetToken ? t('auth.reset_password.confirm_description') : t('auth.reset_password.description')}
        </p>
      </div>
      {resetToken ? (
        <ResetConfirmForm
          t={t}
          onSubmit={doReset}
          runtimeOptions={runtimeOptions}
          pending={pending}
          clearTokens={clearTokens}
        />
      ) : (
        <ResetRequestForm t={t} onSubmit={doReset} pending={pending} clearTokens={clearTokens} />
      )}
    </div>
  );
}

/**
 * 渲染登录标题说明与凭据表单，并按服务配置显示外部身份入口和密码恢复操作。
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
  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-col gap-1.5 text-start">
        <h1 className="!my-0 !text-lg !font-semibold !leading-tight !tracking-tight">{t('auth.login')}</h1>
        <p className="text-sm text-muted-foreground">{t('auth.login.description')}</p>
      </div>
      <UserAuthForm
        login={login}
        t={t}
        runtimeOptions={runtimeOptions}
        pending={pending}
        setReset={setReset}
        oidc={oidc}
        wechatOAuth={wechatOAuth}
      />
    </div>
  );
}
