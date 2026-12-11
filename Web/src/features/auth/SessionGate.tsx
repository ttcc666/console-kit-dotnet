// 根据会话加载结果决定显示认证页面还是已登录工作区。
import { ArrowLeft, Check, LogOut, Rocket, X } from 'lucide-react';
import { useRouter } from '@tanstack/react-router';
import { useState, type ReactNode, type FormEvent } from 'react';
import { AuthLayout } from './auth-layout';
import { LoginScreen, ResetScreen } from './screens';
import { SecurityPanel } from './security';
import { useSession, type SignedInSession } from './session';
import * as api from './api';
import { useLocale } from '@/shared/locale';
import { ThemeSwitch } from '@/components/theme-switch';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';
import { ErrorAlert, StatusAlert } from '@/components/console-fields';
import { TranslatorProvider } from '@/shared/workspace-context';

/**
 * 根据当前会话、凭据链接及 MFA 状态选择认证画面；满足进入条件后才调用子渲染函数。
 * @param props - 由调用方提供的组件参数。
 * @param props.children - 认证完成后调用的渲染函数，接收已登录会话及提示节点。
 * @returns 要渲染的页面内容，隐藏时为 null。
 */
export function SessionGate({
  children,
}: {
  children: (session: SignedInSession, notices: ReactNode) => ReactNode;
}) {
  const session = useSession();
  const router = useRouter();
  const {
    me,
    secured,
    security,
    runtimeOptions,
    error,
    info,
    pending,
    action,
    login,
    leave,
    refreshSecurity,
    setRecoveryCodes,
  } = session;
  const [intent, setIntent] = useState<{ path: string; token: string | null }>(() => ({
    path: location.pathname,
    token: new URLSearchParams(location.hash.slice(1)).get('token'),
  }));
  const [reset, setReset] = useState(false),
    [claimed, setClaimed] = useState(false);
  const invite = intent.path === '/auth/invite' ? intent.token : null;
  const resetToken = intent.path === '/auth/reset' ? intent.token : null;
  const onboarding = intent.path === '/auth/onboarding' ? intent.token : null;
  const authScreen = !me || !secured || reset || intent.path.startsWith('/auth/');
  // Do not fetch localized messages while changing auth state. A signed-in
  // but MFA-pending cookie receives 428 even on the public locale URL.
  const { t } = useLocale({
    enabled: authScreen && (secured || (me === null && !pending)),
    account: secured ? me?.email : undefined,
  });
  /**
   * 从历史地址中移除一次性令牌，同时结束重置与认领流程。
   */
  function clearTokens() {
    router.history.replace('/');
    setIntent({ path: '/', token: null });
    setReset(false);
    setClaimed(false);
  }
  /**
   * 从表单读取可选密码并消费邀请；成功后清除链接令牌并重新加载会话。
   * @param e - 当前表单的提交事件，通过 currentTarget 读取字段。
   */
  function accept(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const password = String(new FormData(e.currentTarget).get('password') ?? '') || undefined;
    action(async () => {
      const result = await api.acceptInvitation(invite ?? '', password);
      clearTokens();
      await session.start();
      session.setLandingTenant(result.tenant);
    });
  }
  /**
   * 用当前开户令牌及表单密码认领租户，再读取新的认证状态。
   * @param e - 当前表单的提交事件，通过 currentTarget 读取字段。
   */
  function claim(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const password = String(new FormData(e.currentTarget).get('password') ?? '') || undefined;
    action(async () => {
      await api.claimTenant(onboarding ?? '', password);
      setClaimed(true);
      await session.start();
    });
  }
  /**
   * 完成已认领租户的开户，清除一次性令牌并设置登录后的目标租户。
   */
  function finish() {
    action(async () => {
      const result = await api.completeTenant(onboarding ?? '');
      clearTokens();
      await session.start();
      session.setLandingTenant(result.tenant);
      session.setInfo(t('auth.onboarding.completed'));
    });
  }
  /**
   * 有重置令牌时提交新密码，否则按表单邮箱发起重置请求。
   * @param data - 经表单校验后的邮箱或新密码输入。
   */
  function doReset(data: { email?: string; password?: string }) {
    return action(async () => {
      if (resetToken) {
        await api.resetConfirm(resetToken, data.password ?? '');
        clearTokens();
        await session.start();
        session.setInfo(t('auth.password_reset.completed'));
      } else {
        await api.resetRequest(data.email ?? '');
        setReset(false);
        session.setInfo(t('auth.password_reset.requested'));
      }
    });
  }
  const notices = (
    <>
      {session.recoveryCodes && (
        <section className="panel note">
          <b>{t('auth.save_recovery_codes')}</b>
          <pre className="secret">{session.recoveryCodes.join('\n')}</pre>
          <Button type="button" onClick={() => setRecoveryCodes(null)}>
            <Check data-icon="inline-start" aria-hidden="true" />
            {t('auth.recovery_codes_saved')}
          </Button>
        </section>
      )}
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {info && <StatusAlert>{info}</StatusAlert>}
    </>
  );
  const invitation = invite && (
    <section className="panel narrow">
      <h2>{t('auth.invitation.title')}</h2>
      <p>{t('auth.invitation.description')}</p>
      <form onSubmit={accept}>
        {!me && (
          <Label>
            {t('auth.new_password')}
            <Input
              name="password"
              type="password"
              minLength={runtimeOptions.passwordMinLength}
              maxLength={runtimeOptions.passwordMaxLength}
              autoComplete="new-password"
              required
            />
          </Label>
        )}
        <div className="flex flex-wrap gap-3">
          <Button disabled={pending}>
            <Check data-icon="inline-start" aria-hidden="true" />
            {t('auth.invitation.accept')}
          </Button>
          <Button variant="outline" type="button" onClick={clearTokens}>
            <X data-icon="inline-start" aria-hidden="true" />
            {t('auth.invitation.cancel')}
          </Button>
        </div>
      </form>
    </section>
  );
  if (!authScreen && me && security)
    return (
      <TranslatorProvider value={t}>
        {children(
          { ...session, me, security },
          <>
            {notices}
            {invitation}
          </>,
        )}
      </TranslatorProvider>
    );
  const securedPanel = security ? (
    <SecurityPanel
      t={t}
      status={security}
      refresh={refreshSecurity}
      showCodes={setRecoveryCodes}
      signout={() => leave()}
      required
    />
  ) : null;
  return (
    <TranslatorProvider value={t}>
      <AuthLayout t={t}>
        <div className="absolute end-4 top-4 z-20 flex items-center gap-2">
          <ThemeSwitch t={t} />
          {me && (
            <Button
              type="button"
              variant="outline"
              onClick={() => {
                setClaimed(false);
                leave();
              }}
              disabled={pending}
            >
              <LogOut data-icon="inline-start" aria-hidden="true" />
              {t('auth.logout')}
            </Button>
          )}
        </div>
        <main id="content" className="console-content w-full min-w-0">
          {notices}
          {me === undefined ? (
            <p>{t('auth.loading')}</p>
          ) : reset || resetToken ? (
            <ResetScreen {...{ t, doReset, resetToken, runtimeOptions, pending, clearTokens }} />
          ) : !me ? (
            <LoginScreen
              {...{ login, t, runtimeOptions, pending, setReset }}
              oidc={runtimeOptions.oidc}
              wechatOAuth={runtimeOptions.wechatOAuth}
            />
          ) : !security ? (
            <p role="status">{t('auth.checking_security')}</p>
          ) : !secured ? (
            securedPanel
          ) : null}
          {authScreen && !invite && !onboarding && !resetToken && intent.path.startsWith('/auth/') && (
            <section>
              <ErrorAlert>{t('auth.missing_token')}</ErrorAlert>
              <Button onClick={clearTokens}>
                <ArrowLeft data-icon="inline-start" aria-hidden="true" />
                {t('auth.back')}
              </Button>
            </section>
          )}
          {invitation}
          {onboarding && (
            <section className="panel narrow mt-4">
              <h2>{t('auth.onboarding.title')}</h2>
              {!claimed ? (
                <form onSubmit={claim}>
                  <p>{t('auth.onboarding.claim_description')}</p>
                  {!me && (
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
                  )}
                  <Button disabled={pending}>
                    <Check data-icon="inline-start" aria-hidden="true" />
                    {t('auth.onboarding.claim')}
                  </Button>
                </form>
              ) : (
                <>
                  <p>
                    {security?.mfaEnabled
                      ? t('auth.onboarding.claimed_description')
                      : t('auth.onboarding.claimed_optional_description')}
                  </p>
                  {secured && security && security.mfaEnabled && !security.recent && (
                    <SecurityPanel
                      t={t}
                      status={security}
                      refresh={refreshSecurity}
                      showCodes={setRecoveryCodes}
                    />
                  )}
                  <Button
                    type="button"
                    disabled={pending || (!!security?.mfaEnabled && (!security.enrolled || !security.recent))}
                    onClick={finish}
                  >
                    <Rocket data-icon="inline-start" aria-hidden="true" />
                    {t('auth.onboarding.activate')}
                  </Button>
                </>
              )}
              <Button
                type="button"
                variant="outline"
                className="mt-3"
                disabled={pending}
                onClick={clearTokens}
              >
                <X data-icon="inline-start" aria-hidden="true" />
                {t('auth.onboarding.close')}
              </Button>
            </section>
          )}
        </main>
      </AuthLayout>
    </TranslatorProvider>
  );
}
