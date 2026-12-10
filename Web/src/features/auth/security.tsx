// 提供账号安全设置及 MFA 相关交互。
import { type FormEvent, type ReactNode, useState } from 'react';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Disclosure, ErrorAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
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
  status: SecurityStatus;
  refresh: () => Promise<void> | void;
  showCodes: (codes: string[]) => void;
  signout?: () => void;
  required?: boolean;
};

/**
 * 管理 MFA 设置、验证与恢复码操作，在请求期间禁用重复提交并呈现失败原因。
 */
export function SecurityPanel({ status, refresh, showCodes, signout, required = false }: SecurityPanelProps) {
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

  const codeField = (label = '验证码或恢复码') => (
    <Label>
      {label}
      <Input name="code" required maxLength={80} autoComplete="one-time-code" />
    </Label>
  );

  return panel(
    required ? '需要完成双重验证' : '账号安全 · MFA',
    <>
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {!status.enrolled && !setup && (
        <form
          onSubmit={handleForm(async (fields) =>
            setSetup(await startEnrollment(String(fields.get('password') ?? ''))),
          )}
        >
          <p>用验证器应用添加此账号。绑定前需要确认当前密码。</p>
          <Label>
            当前密码
            <Input name="password" type="password" maxLength={20} required autoComplete="current-password" />
          </Label>
          <Button disabled={working}>开始绑定</Button>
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
          <p>在验证器中手动添加「基于时间」的账号，然后输入下面的密钥。请不要分享。</p>
          <pre className="secret">{setup.secret}</pre>
          {codeField('验证器当前的 6 位验证码')}
          <Button disabled={working}>确认绑定</Button>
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
          <Button disabled={working}>{status.verified ? '重新验证' : '完成验证'}</Button>
        </form>
      )}
      {status.enrolled && status.verified && (
        <>
          <p>双重验证已启用。{status.recent ? '本次验证可用于敏感操作。' : '敏感操作前需重新验证。'}</p>
          <Disclosure label="重置恢复码">
            <form
              onSubmit={handleForm(async (fields) =>
                showCodes((await rotateRecovery(String(fields.get('code') ?? ''))).recoveryCodes),
              )}
            >
              {codeField('验证器的新验证码')}
              <Button disabled={working}>生成新恢复码</Button>
            </form>
          </Disclosure>
        </>
      )}
      {required && signout && (
        <Button type="button" variant="outline" className="mt-3" onClick={signout}>
          退出
        </Button>
      )}
    </>,
  );
}
