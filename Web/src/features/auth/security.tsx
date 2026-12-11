// 提供账号安全设置及 MFA 相关交互。
import { Check, LogOut, RefreshCw, ShieldCheck } from 'lucide-react';
import { type FormEvent, type ReactNode, useState } from 'react';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Disclosure, ErrorAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import type { Translator } from '@/shared/workspace-context';
import { asError } from '@/shared/api/client';
import {
  confirmEnrollment,
  rotateRecovery,
  type SecurityStatus,
  startEnrollment,
  verifySecurityCode,
} from './api';

const panel = (title: string, children: ReactNode) => (
  <section className="panel">
    <h2>{title}</h2>
    {children}
  </section>
);

export type SecurityPanelProps = {
  t: Translator;
  status: SecurityStatus;
  refresh: () => Promise<void> | void;
  showCodes: (codes: string[]) => void;
  signout?: () => void;
  required?: boolean;
};

/**
 * 管理 MFA 设置、验证与恢复码操作，在请求期间禁用重复提交并呈现失败原因。
 */
export function SecurityPanel({
  t,
  status,
  refresh,
  showCodes,
  signout,
  required = false,
}: SecurityPanelProps) {
  const [setup, setSetup] = useState<{ secret: string } | null>(null);
  const [error, setError] = useState('');
  const [working, setWorking] = useState(false);

  function handleForm(fn: (fields: FormData) => Promise<void>) {
    return async (e: FormEvent<HTMLFormElement>) => {
      e.preventDefault();
      const fields = new FormData(e.currentTarget);
      setWorking(true);
      setError('');
      try {
        await fn(fields);
      } catch (ex: unknown) {
        setError(asError(ex).message);
      } finally {
        setWorking(false);
      }
    };
  }

  const codeField = (label = t('auth.security.code_or_recovery')) => (
    <Label>
      {label}
      <Input name="code" required maxLength={80} autoComplete="one-time-code" />
    </Label>
  );

  return panel(
    required ? t('auth.security.required_title') : t('auth.security.title'),
    <>
      {!status.mfaEnabled && (
        <p className="mb-3 text-sm text-muted-foreground">{t('auth.security.policy_optional_notice')}</p>
      )}
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {!status.enrolled && !setup && (
        <form
          onSubmit={handleForm(async (fields) =>
            setSetup(await startEnrollment(String(fields.get('password') ?? ''))),
          )}
        >
          <p>{t('auth.security.start_description')}</p>
          <Label>
            {t('auth.security.current_password')}
            <Input name="password" type="password" maxLength={20} required autoComplete="current-password" />
          </Label>
          <Button disabled={working}>
            <ShieldCheck data-icon="inline-start" aria-hidden="true" />
            {t('auth.security.start')}
          </Button>
        </form>
      )}
      {!status.enrolled && setup && (
        <form
          onSubmit={handleForm(async (fields) => {
            const res = await confirmEnrollment(String(fields.get('code') ?? ''));
            showCodes(res.recoveryCodes);
            setSetup(null);
            await refresh();
          })}
        >
          <p>{t('auth.security.manual_description')}</p>
          <pre className="secret">{setup.secret}</pre>
          {codeField(t('auth.security.current_code'))}
          <Button disabled={working}>
            <Check data-icon="inline-start" aria-hidden="true" />
            {t('auth.security.confirm')}
          </Button>
        </form>
      )}
      {status.enrolled && (!status.verified || !status.recent) && (
        <form
          onSubmit={handleForm(async (fields) => {
            await verifySecurityCode(String(fields.get('code') ?? ''));
            await refresh();
          })}
        >
          {codeField()}
          <Button disabled={working}>
            <ShieldCheck data-icon="inline-start" aria-hidden="true" />
            {status.verified ? t('auth.security.reverify') : t('auth.security.verify')}
          </Button>
        </form>
      )}
      {status.enrolled && status.verified && (
        <>
          <p>
            {t('auth.security.enabled')}
            {status.recent ? t('auth.security.recent_ok') : t('auth.security.recent_required')}
          </p>
          <Disclosure label={t('auth.security.reset_codes')}>
            <form
              onSubmit={handleForm(async (fields) =>
                showCodes((await rotateRecovery(String(fields.get('code') ?? ''))).recoveryCodes),
              )}
            >
              {codeField(t('auth.security.new_code'))}
              <Button disabled={working}>
                <RefreshCw data-icon="inline-start" aria-hidden="true" />
                {t('auth.security.generate_codes')}
              </Button>
            </form>
          </Disclosure>
        </>
      )}
      {required && signout && (
        <Button type="button" variant="outline" className="mt-3" onClick={signout}>
          <LogOut data-icon="inline-start" aria-hidden="true" />
          {t('auth.logout')}
        </Button>
      )}
    </>,
  );
}
