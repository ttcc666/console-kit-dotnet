// 展示当前账号资料及可执行的个人资料操作。
import { KeyRound, LogOut, Save } from 'lucide-react';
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
      setError(e instanceof Error ? e.message : t('auth.profile.operation_failed'));
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <Panel title={t('auth.profile.title')} description={t('auth.profile.description')}>
        {error && <ErrorAlert>{error}</ErrorAlert>}
        {notice && <StatusAlert>{notice}</StatusAlert>}
        <div className="mb-4 flex items-center gap-3">
          {avatarUrl ? (
            <img
              src={avatarUrl}
              alt={t('auth.profile.avatar_alt')}
              className="size-12 rounded-full border object-cover"
            />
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
            }, t('auth.profile.basic_saved'));
          }}
        >
          <Label>
            {t('auth.profile.display_name')}
            <Input value={displayName} maxLength={80} onChange={(e) => setDisplayName(e.target.value)} />
          </Label>
          <Label>
            {t('auth.profile.avatar_url')}
            <Input
              value={avatarUrl}
              maxLength={300}
              placeholder={t('auth.profile.avatar_placeholder')}
              onChange={(e) => setAvatarUrl(e.target.value)}
            />
          </Label>
          <div className="flex flex-wrap gap-2 sm:col-span-2">
            <Button type="submit" disabled={busy || pending}>
              <Save data-icon="inline-start" aria-hidden="true" />
              {t('auth.profile.save_basic')}
            </Button>
            <Button type="button" variant="outline" disabled={pending} onClick={() => leave(true)}>
              <LogOut data-icon="inline-start" aria-hidden="true" />
              {t('auth.profile.revoke_all')}
            </Button>
          </div>
        </form>
      </Panel>

      <Panel title={t('auth.profile.contact_title')} description={t('auth.profile.contact_description')}>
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
            }, t('auth.profile.contact_saved'));
          }}
        >
          <Label>
            {t('auth.email')}
            <Input type="email" required value={email} onChange={(e) => setEmail(e.target.value)} />
          </Label>
          <Label>
            {t('auth.profile.phone')}
            <Input value={phone} maxLength={32} onChange={(e) => setPhone(e.target.value)} />
          </Label>
          <Label>
            {t('auth.profile.confirm_password')}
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
              <Save data-icon="inline-start" aria-hidden="true" />
              {t('auth.profile.update_contact')}
            </Button>
          </div>
        </form>
      </Panel>

      <Panel
        title={t('auth.profile.change_password_title')}
        description={t('auth.profile.password_description')}
      >
        <form
          className="grid gap-3 sm:grid-cols-2"
          onSubmit={(e) => {
            e.preventDefault();
            runForm(async () => {
              await updatePassword({ currentPassword, newPassword });
              setCurrentPassword('');
              setNewPassword('');
            }, t('auth.profile.password_saved'));
          }}
        >
          <Label>
            {t('auth.profile.confirm_password')}
            <Input
              type="password"
              required
              maxLength={maxPassword}
              value={currentPassword}
              onChange={(e) => setCurrentPassword(e.target.value)}
            />
          </Label>
          <Label>
            {t('auth.profile.new_password')}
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
              <KeyRound data-icon="inline-start" aria-hidden="true" />
              {t('auth.profile.change_password')}
            </Button>
          </div>
        </form>
      </Panel>

      <Panel
        title={t('auth.profile.preferences')}
        description={base ? t('auth.profile.tenant_preferences') : t('auth.profile.platform_preferences')}
      >
        <TableDensity />
        <FetchState resource={profileLocale}>
          <Label>
            {t('label.locale')}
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
      {security && (
        <SecurityPanel t={t} status={security} refresh={refreshSecurity} showCodes={setRecoveryCodes} />
      )}
      <Sessions t={t} onSignedOut={sessionSignedOut} />
    </>
  );
}
