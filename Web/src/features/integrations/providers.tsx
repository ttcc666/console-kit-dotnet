// 呈现 API 文档及外部服务的配置、可用状态和操作入口。
import { type FormEvent, useState } from 'react';
import { Label } from '@/components/ui/label';
import { FieldSelect, FieldOption, ErrorAlert, StatusAlert } from '@/components/console-fields';
import { Eye, FileDown, Globe, RefreshCw, Send, X } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { Badge } from '@/components/ui/badge';
import { FetchState, Panel } from '@/shared/admin';
import { ApiError, asError } from '@/shared/api/client';
import type { Resource } from '@/shared/api/query';
import { useWorkspace } from '@/shared/workspace-context';
import { verifySecurityCode, type SecurityStatus } from '@/features/auth';
import {
  type Delivery,
  fetchExternalNotificationStatus,
  type ResponseIntegrationFlags,
  sendExternalNotification,
} from './api';

export function ApiDocumentation() {
  const { t } = useWorkspace();
  return (
    <Panel
      title={t('integrations.providers.api_docs.title')}
      description={t('integrations.providers.api_docs.description')}
    >
      <div className="actions">
        <Button asChild>
          <a href="/swagger" target="_blank" rel="noopener noreferrer">
            <Globe data-icon="inline-start" aria-hidden="true" />
            Swagger
          </a>
        </Button>
        <Button asChild variant="outline">
          <a href="/knife4j" target="_blank" rel="noopener noreferrer">
            <Globe data-icon="inline-start" aria-hidden="true" />
            Knife4j
          </a>
        </Button>
        <Button asChild variant="outline">
          <a href="/openapi/v1.json" target="_blank" rel="noopener noreferrer">
            <FileDown data-icon="inline-start" aria-hidden="true" />
            {t('integrations.providers.api_docs.open_json')}
          </a>
        </Button>
      </div>
    </Panel>
  );
}

type IntegrationFlagKey = keyof Omit<ResponseIntegrationFlags, 'docs'>;
type NotifyChannel = 'mail' | 'sms';

const requestId = () =>
  typeof crypto.randomUUID === 'function'
    ? crypto.randomUUID()
    : '10000000-1000-4000-8000-100000000000'.replace(/[018]/g, (c) =>
        (Number(c) ^ (crypto.getRandomValues(new Uint8Array(1))[0] & (15 >> (Number(c) / 4)))).toString(16),
      );

type StagedNotification = {
  channel: NotifyChannel;
  payload: Delivery;
  attempted: boolean;
};

/**
 * 根据提供方可用状态及用户权限展示通知操作，发送前暂存草稿并在必要时要求最近一次身份验证。
 */
export function ExternalIntegrations({
  base,
  owner,
  security,
  refreshSecurity,
  resource,
}: {
  base?: string;
  owner?: boolean;
  security: SecurityStatus | null | undefined;
  refreshSecurity: () => Promise<void> | void;
  resource: Resource<ResponseIntegrationFlags>;
}) {
  const { t } = useWorkspace();
  const integrationNames: Record<IntegrationFlagKey, string> = {
    mail: 'integrations.providers.name.mail',
    sms: 'integrations.providers.name.sms',
    wechatMini: 'integrations.providers.name.wechatMini',
    wechatOAuth: 'integrations.providers.name.wechatOAuth',
    wechatPay: 'integrations.providers.name.wechatPay',
  };
  const deliveryLabels: Record<string, string> = {
    accepted: t('integrations.providers.delivery.accepted'),
    rejected: t('integrations.providers.delivery.rejected'),
    unknown: t('integrations.providers.delivery.unknown'),
    submitting: t('integrations.providers.delivery.submitting'),
  };
  const status = resource.data;
  const [draft, setDraft] = useState<StagedNotification | null>(null);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState('');
  const [outcome, setOutcome] = useState<string | null>(null);
  const [confirmCode, setConfirmCode] = useState('');
  const [needsCode, setNeedsCode] = useState(Boolean(security?.mfaEnabled && !security?.recent));
  const channels = (['mail', 'sms'] as const).filter((key) => Boolean(status?.[key]));
  const [channel, setChannel] = useState<NotifyChannel>('mail');
  const activeChannel: NotifyChannel = channels.includes(channel) ? channel : (channels[0] ?? 'mail');

  function stage(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setError('');
    setOutcome(null);
    setConfirmCode('');
    setNeedsCode(Boolean(security?.mfaEnabled && !security?.recent));
    const data = new FormData(e.currentTarget);
    const chosen = (String(data.get('channel') ?? 'mail') === 'sms' ? 'sms' : 'mail') as NotifyChannel;
    const recipient = String(data.get('recipient') ?? '').trim();
    if (chosen === 'sms' && !/^\+[1-9][0-9]{6,14}$/.test(recipient)) {
      setError(t('integrations.providers.error.phone_format'));
      return;
    }
    const parameters =
      chosen === 'sms'
        ? String(data.get('parameters') ?? '')
            .split(/\r?\n/)
            .map((x) => x.trim())
            .filter(Boolean)
        : null;
    if ((parameters?.length ?? 0) > 8 || parameters?.some((x) => x.length > 32)) {
      setError(t('integrations.providers.error.sms_parameters'));
      return;
    }
    const payload: Delivery = {
      requestId: requestId(),
      recipient,
      subject: chosen === 'mail' ? String(data.get('subject') ?? '') : null,
      body: chosen === 'mail' ? String(data.get('body') ?? '') : null,
      parameters,
    };
    setDraft({ channel: chosen, payload, attempted: false });
  }

  async function commit() {
    if (!draft || draft.attempted || !base) return;
    setPending(true);
    setError('');
    try {
      if (needsCode) {
        if (!confirmCode.trim()) {
          setError(t('integrations.providers.error.verification_code'));
          return;
        }
        await verifySecurityCode(confirmCode.trim());
        await refreshSecurity();
        setNeedsCode(false);
      }
      setDraft({ ...draft, attempted: true });
      const data = await sendExternalNotification(base, draft.channel, draft.payload);
      setOutcome(data.status);
    } catch (err: unknown) {
      if (err instanceof ApiError && err.code === 'mfa_recent_required') {
        setNeedsCode(true);
        setDraft({ ...draft, attempted: false });
      } else if (err instanceof ApiError && [400, 403, 409, 429].includes(err.status)) {
        setDraft({ ...draft, attempted: false });
      }
      setError(asError(err).message);
    } finally {
      setConfirmCode('');
      setPending(false);
    }
  }

  async function check() {
    if (!draft || !base) return;
    setError('');
    setPending(true);
    try {
      const data = await fetchExternalNotificationStatus(base, draft.channel, draft.payload.requestId);
      setOutcome(data.status);
    } catch (err: unknown) {
      setError(
        err instanceof ApiError && err.status === 404
          ? t('integrations.providers.error.status_not_found')
          : asError(err).message,
      );
    } finally {
      setPending(false);
    }
  }

  return (
    <Panel title={t('integrations.providers.title')} description={t('integrations.providers.description')}>
      <FetchState resource={resource}>
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
          {(Object.keys(integrationNames) as IntegrationFlagKey[]).map((key) => (
            <div
              className="flex items-center justify-between gap-3 rounded-lg border border-border p-3 text-sm"
              key={key}
            >
              <strong>{t(integrationNames[key])}</strong>
              <Badge variant={status?.[key] ? 'secondary' : 'outline'}>
                {status?.[key]
                  ? t('integrations.providers.configured')
                  : t('integrations.providers.not_configured')}
              </Badge>
            </div>
          ))}
        </div>
      </FetchState>
      {owner && base && channels.length > 0 && (
        <div className="mt-5 border-t border-border pt-3">
          <h2>{t('integrations.providers.send_title')}</h2>
          <p className="text-sm text-muted-foreground">{t('integrations.providers.send_description')}</p>
          {error && <ErrorAlert>{error}</ErrorAlert>}
          {!draft ? (
            <form className="mt-3" onSubmit={stage}>
              <Label>
                {t('integrations.providers.channel')}
                <FieldSelect
                  name="channel"
                  value={activeChannel}
                  onChange={(e) => setChannel(e.target.value as NotifyChannel)}
                >
                  {channels.map((key) => (
                    <FieldOption value={key} key={key}>
                      {t(integrationNames[key])}
                    </FieldOption>
                  ))}
                </FieldSelect>
              </Label>
              <Label>
                {t('integrations.providers.recipient')}
                <Input
                  name="recipient"
                  required
                  type={activeChannel === 'sms' ? 'tel' : 'email'}
                  maxLength={254}
                  key={activeChannel}
                  placeholder={activeChannel === 'sms' ? '+8613800000000' : undefined}
                />
              </Label>
              {activeChannel === 'mail' ? (
                <>
                  <Label>
                    {t('integrations.providers.subject')}
                    <Input name="subject" required maxLength={120} />
                  </Label>
                  <Label>
                    {t('integrations.providers.body')}
                    <Textarea name="body" required maxLength={3000} />
                  </Label>
                </>
              ) : (
                <Label>
                  {t('integrations.providers.sms_parameters')}
                  <Textarea name="parameters" maxLength={264} />
                </Label>
              )}
              <Button>
                <Eye data-icon="inline-start" aria-hidden="true" />
                {t('integrations.providers.preview_send')}
              </Button>
            </form>
          ) : (
            <div className="panel mt-3">
              <h3>
                {draft.attempted
                  ? t('integrations.providers.submission_record')
                  : t('integrations.providers.review_content')}
              </h3>
              <p>
                {t(integrationNames[draft.channel])} · <strong>{draft.payload.recipient}</strong>
              </p>
              {draft.payload.subject && <p className="mt-2 font-semibold">{draft.payload.subject}</p>}
              <p className="mt-2 whitespace-pre-wrap [overflow-wrap:anywhere] text-sm">
                {draft.payload.body ?? draft.payload.parameters?.join('\n') ?? ''}
              </p>
              {draft.attempted && (
                <p className="mt-2 break-all text-xs text-muted-foreground">
                  {t('integrations.providers.request_id')} {draft.payload.requestId}
                </p>
              )}
              {outcome && <StatusAlert>{deliveryLabels[outcome] ?? outcome}</StatusAlert>}
              {!draft.attempted && needsCode && (
                <Label>
                  {t('integrations.providers.verification_code')}
                  <Input
                    required
                    autoComplete="one-time-code"
                    value={confirmCode}
                    onChange={(e) => setConfirmCode(e.target.value)}
                  />
                </Label>
              )}
              <div className="actions mt-3">
                {!draft.attempted ? (
                  <Button type="button" disabled={pending} onClick={commit}>
                    <Send data-icon="inline-start" aria-hidden="true" />
                    {t('integrations.providers.confirm_send')}
                  </Button>
                ) : (
                  <Button type="button" variant="outline" disabled={pending} onClick={check}>
                    <RefreshCw data-icon="inline-start" aria-hidden="true" />
                    {t('integrations.providers.check_status')}
                  </Button>
                )}
                <Button
                  type="button"
                  variant="outline"
                  disabled={pending}
                  onClick={() => {
                    setDraft(null);
                    setOutcome(null);
                    setError('');
                  }}
                >
                  <X data-icon="inline-start" aria-hidden="true" />
                  {t('integrations.providers.close')}
                </Button>
              </div>
            </div>
          )}
        </div>
      )}
    </Panel>
  );
}
