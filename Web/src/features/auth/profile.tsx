// 展示当前账号资料及可执行的个人资料操作。
import { useEffect, useState } from 'react';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { useWorkspace } from '@/shared/workspace-context';
import { asArray, FetchState, Panel, TableDensity } from '@/shared/admin';
import { ErrorAlert, FieldSelect, FieldOption, StatusAlert } from '@/components/console-fields';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';
import { fetchProfile, saveContact, saveProfile, updatePassword } from './api';
import { SecurityPanel } from './security';
import { Sessions } from './sessions';

export function ProfilePage() {
  const { session, base, locale } = useWorkspace();
  const {
    me,
    security,
    runtimeOptions,
    pending,
    action,
    leave,
    refreshSecurity,
    setRecoveryCodes,
    sessionSignedOut,
  } = session;
  const minPassword = runtimeOptions?.passwordMinLength ?? 8;
  const maxPassword = runtimeOptions?.passwordMaxLength ?? 20;
  const { t, activeLocale, profileLocale, change } = locale;
  const profile = useGeneratedResource(operationPath('getProfile'), (signal) => fetchProfile(signal));
  const [displayName, setDisplayName] = useState('');
  const [avatarUrl, setAvatarUrl] = useState('');
  const [email, setEmail] = useState(me?.email ?? '');
  const [phone, setPhone] = useState('');
  const [contactPassword, setContactPassword] = useState('');
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  useEffect(() => {
    if (!profile.data) return;
    setDisplayName(profile.data.displayName ?? '');
    setAvatarUrl(profile.data.avatarUrl ?? '');
    setEmail(profile.data.email ?? me?.email ?? '');
    setPhone(profile.data.phone ?? '');
  }, [profile.data, me?.email]);

  async function runForm(fn: () => Promise<void>, successMessage: string) {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await fn();
      setNotice(successMessage);
    } catch (e) {
      setError(e instanceof Error ? e.message : '操作失败。');
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <Panel title="个人资料与会话" description="会话设备与双重验证只对本人显示。">
        {error && <ErrorAlert>{error}</ErrorAlert>}
        {notice && <StatusAlert>{notice}</StatusAlert>}
        <div className="mb-4 flex items-center gap-3">
          {avatarUrl ? (
            <img src={avatarUrl} alt="头像" className="size-12 rounded-full border object-cover" />
          ) : null}
          <div>
            <p className="font-medium">{displayName || me.email}</p>
            <p className="text-sm text-muted-foreground [overflow-wrap:anywhere]">{email || me.email}</p>
          </div>
        </div>
        <form
          className="mb-4 grid gap-3 sm:grid-cols-2"
          onSubmit={(e) => {
            e.preventDefault();
            runForm(async () => {
              await saveProfile({ displayName, avatarUrl });
              profile.reload();
              window.dispatchEvent(new Event('consolekit:profile-updated'));
            }, '基本信息已更新。');
          }}
        >
          <Label>
            显示名称 / 昵称
            <Input value={displayName} maxLength={80} onChange={(e) => setDisplayName(e.target.value)} />
          </Label>
          <Label>
            头像地址
            <Input
              value={avatarUrl}
              maxLength={300}
              placeholder="站内路径或 https://..."
              onChange={(e) => setAvatarUrl(e.target.value)}
            />
          </Label>
          <div className="flex flex-wrap gap-2 sm:col-span-2">
            <Button type="submit" disabled={busy || pending}>
              保存基本信息
            </Button>
            <Button type="button" variant="outline" disabled={pending} onClick={() => leave(true)}>
              注销所有会话
            </Button>
          </div>
        </form>
      </Panel>

      <Panel title="修改手机与邮箱" description="修改邮箱将刷新当前登录凭据并注销其他会话。">
        <form
          className="grid gap-3 sm:grid-cols-3"
          onSubmit={(e) => {
            e.preventDefault();
            runForm(async () => {
              await saveContact({
                currentPassword: contactPassword,
                email,
                phone,
              });
              setContactPassword('');
              profile.reload();
              await refreshSecurity?.();
            }, '手机与邮箱已更新。');
          }}
        >
          <Label>
            邮箱
            <Input type="email" required value={email} onChange={(e) => setEmail(e.target.value)} />
          </Label>
          <Label>
            手机号
            <Input value={phone} maxLength={32} onChange={(e) => setPhone(e.target.value)} />
          </Label>
          <Label>
            当前密码（确认身份）
            <Input
              type="password"
              required
              maxLength={maxPassword}
              value={contactPassword}
              onChange={(e) => setContactPassword(e.target.value)}
            />
          </Label>
          <div className="sm:col-span-3">
            <Button type="submit" disabled={busy || pending}>
              更新联系方式
            </Button>
          </div>
        </form>
      </Panel>

      <Panel title="修改密码" description="修改密码后会自动注销其他设备的历史会话。">
        <form
          className="grid gap-3 sm:grid-cols-2"
          onSubmit={(e) => {
            e.preventDefault();
            runForm(async () => {
              await updatePassword({ currentPassword, newPassword });
              setCurrentPassword('');
              setNewPassword('');
            }, '密码已修改。');
          }}
        >
          <Label>
            当前密码
            <Input
              type="password"
              required
              maxLength={maxPassword}
              value={currentPassword}
              onChange={(e) => setCurrentPassword(e.target.value)}
            />
          </Label>
          <Label>
            新密码
            <Input
              type="password"
              required
              minLength={minPassword}
              maxLength={maxPassword}
              value={newPassword}
              onChange={(e) => setNewPassword(e.target.value)}
            />
          </Label>
          <div className="sm:col-span-2">
            <Button type="submit" disabled={busy || pending}>
              修改密码
            </Button>
          </div>
        </form>
      </Panel>

      <Panel
        title="显示偏好"
        description={
          base
            ? '表格密度和分页大小适用于此账号和当前租户；语言跟随账号。'
            : '表格外观适用于此账号的平台页面；语言跟随账号。'
        }
      >
        <TableDensity />
        <FetchState resource={profileLocale}>
          <Label>
            {t('label.locale', '界面语言')}
            <FieldSelect
              value={activeLocale}
              onChange={(e) => {
                const value = e.target.value;
                action(() => change(value));
              }}
              disabled={pending}
            >
              {asArray<{ key: string; label: string }>(profileLocale.data?.locales).map((item) => (
                <FieldOption value={item.key} key={item.key}>
                  {item.label}
                </FieldOption>
              ))}
            </FieldSelect>
          </Label>
        </FetchState>
      </Panel>
      {security && <SecurityPanel status={security} refresh={refreshSecurity} showCodes={setRecoveryCodes} />}
      <Sessions onSignedOut={sessionSignedOut} />
    </>
  );
}
