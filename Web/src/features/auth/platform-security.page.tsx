import { Save, ShieldCheck, ShieldOff } from 'lucide-react';
import { useEffect, useState } from 'react';
import { ErrorAlert, FieldCheckbox, StatusAlert } from '@/components/console-fields';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Label } from '@/components/ui/label';
import { FetchState, Panel } from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { useWorkspace } from '@/shared/workspace-context';
import { fetchPlatformSecuritySettings, savePlatformSecuritySettings } from './api';

/**
 * 管理平台级 MFA 双因素验证总开关，控制是否强制管理员与敏感操作进行二次验证。
 */
export default function PlatformSecurityPage() {
  const { security, refreshSecurity, t } = useWorkspace();
  const resource = useGeneratedResource(operationPath('getPlatformSecuritySettings'), (signal) =>
    fetchPlatformSecuritySettings(signal),
  );
  const [mfaRequired, setMfaRequired] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  useEffect(() => {
    if (resource.data) setMfaRequired(resource.data.mfaRequired);
  }, [resource.data]);

  async function save() {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const updated = await savePlatformSecuritySettings(mfaRequired);
      setMfaRequired(updated.mfaRequired);
      await refreshSecurity();
      if (!updated.mfaRequired || security.verified) resource.reload();
      setNotice(
        updated.mfaRequired
          ? t('auth.platform_security.saved_enabled')
          : t('auth.platform_security.saved_disabled'),
      );
    } catch (ex: unknown) {
      setError(asError(ex).message);
    } finally {
      setBusy(false);
    }
  }

  const currentEnabled = resource.data?.mfaRequired ?? mfaRequired;

  return (
    <Panel
      title={t('auth.platform_security.title')}
      description={t('auth.platform_security.description')}
      action={
        <Badge variant={currentEnabled ? 'default' : 'secondary'}>
          {currentEnabled ? (
            <ShieldCheck className="size-3.5" aria-hidden="true" />
          ) : (
            <ShieldOff className="size-3.5" aria-hidden="true" />
          )}
          {currentEnabled
            ? t('auth.platform_security.status_enabled')
            : t('auth.platform_security.status_disabled')}
        </Badge>
      }
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      <FetchState resource={resource}>
        {resource.data && (
          <div className="space-y-4">
            <Label className="check">
              <FieldCheckbox
                checked={mfaRequired}
                disabled={busy}
                onCheckedChange={(checked) => setMfaRequired(checked === true)}
              />
              {t('auth.platform_security.mfa_required_label')}
            </Label>
            <p className="text-sm text-muted-foreground">{t('auth.platform_security.mfa_required_help')}</p>
            <Button type="button" disabled={busy || mfaRequired === resource.data.mfaRequired} onClick={save}>
              <Save data-icon="inline-start" aria-hidden="true" />
              {t('action.save')}
            </Button>
          </div>
        )}
      </FetchState>
    </Panel>
  );
}
