// 呈现 API 文档及外部服务的配置、可用状态和操作入口。
import { type FormEvent, useState } from 'react';
import { Label } from '@/components/ui/label';
import { FieldSelect, FieldOption, ErrorAlert, StatusAlert } from '@/components/console-fields';
import { FileDown, Globe, RefreshCw } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { Badge } from '@/components/ui/badge';
import { FetchState, Panel } from '@/shared/admin';
import { ApiError, asError } from '@/shared/api/client';
import type { Resource } from '@/shared/api/query';
import { verifySecurityCode, type SecurityStatus } from '@/features/auth/api';
import {
  type Delivery,
  fetchExternalNotificationStatus,
  type ResponseIntegrationFlags,
  sendExternalNotification,
} from './api';

export function ApiDocumentation() {
  return (
    <Panel
      title="API 文档"
      description="在已配置的 OpenAPI 界面查看实际接口定义，也可以下载 JSON 给客户端工具使用。"
    >
      <div className="actions">
        <Button asChild>
          <a href="/swagger" target="_blank" rel="noopener noreferrer">
            <Globe />
            Swagger
          </a>
        </Button>
        <Button asChild variant="outline">
          <a href="/knife4j" target="_blank" rel="noopener noreferrer">
            <Globe />
            Knife4j
          </a>
        </Button>
        <Button asChild variant="outline">
          <a href="/openapi/v1.json" target="_blank" rel="noopener noreferrer">
            <FileDown />
            查看 OpenAPI JSON
          </a>
        </Button>
      </div>
    </Panel>
  );
}

type IntegrationFlagKey = keyof Omit<ResponseIntegrationFlags, 'docs'>;
type NotifyChannel = 'mail' | 'sms';

const integrationNames: Record<IntegrationFlagKey, string> = {
  mail: 'SMTP 邮件',
  sms: '腾讯云短信',
  wechatMini: '微信小程序登录',
  wechatOAuth: '微信网页 OAuth',
  wechatPay: '微信支付回调',
};

const deliveryLabels: Record<string, string> = {
  accepted: '服务商已受理（不代表已送达）',
  rejected: '服务商拒绝',
  unknown: '结果未知，不要重复发送',
  submitting: '提交中，等待服务商结果',
};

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
  const status = resource.data;
  const [draft, setDraft] = useState<StagedNotification | null>(null);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState('');
  const [outcome, setOutcome] = useState<string | null>(null);
  const [confirmCode, setConfirmCode] = useState('');
  const [needsCode, setNeedsCode] = useState(!security?.recent);
  const channels = (['mail', 'sms'] as const).filter((key) => Boolean(status?.[key]));
  const [channel, setChannel] = useState<NotifyChannel>('mail');
  const activeChannel: NotifyChannel = channels.includes(channel) ? channel : (channels[0] ?? 'mail');

  function stage(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setError('');
    setOutcome(null);
    setConfirmCode('');
    setNeedsCode(!security?.recent);
    const data = new FormData(e.currentTarget);
    const chosen = (String(data.get('channel') ?? 'mail') === 'sms' ? 'sms' : 'mail') as NotifyChannel;
    const recipient = String(data.get('recipient') ?? '').trim();
    if (chosen === 'sms' && !/^\+[1-9][0-9]{6,14}$/.test(recipient)) {
      setError('手机号需要国际区号，例如以 +86 开头。');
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
      setError('短信模板参数最多 8 项，每项最多 32 个字。');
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
          setError('请输入当前验证器验证码。');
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
          ? '服务器尚未找到提交记录，不代表服务商未收到。请勿盲目重复发送。'
          : asError(err).message,
      );
    } finally {
      setPending(false);
    }
  }

  return (
    <Panel title="第三方集成" description="只展示服务端配置是否完整；不显示密钥，也不自动调用外部服务。">
      <FetchState resource={resource}>
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
          {(Object.entries(integrationNames) as [IntegrationFlagKey, string][]).map(([key, label]) => (
            <div
              className="flex items-center justify-between gap-3 rounded-lg border border-border p-3 text-sm"
              key={key}
            >
              <strong>{label}</strong>
              <Badge variant={status?.[key] ? 'secondary' : 'outline'}>
                {status?.[key] ? '配置已就绪' : '未配置'}
              </Badge>
            </div>
          ))}
        </div>
      </FetchState>
      {owner && base && channels.length > 0 && (
        <div className="mt-5 border-t border-border pt-3">
          <h2>发送外部通知</h2>
          <p className="text-sm text-muted-foreground">
            仅可发给服务器允许的收件地址。发送前请核对内容及收件人。
          </p>
          {error && <ErrorAlert>{error}</ErrorAlert>}
          {!draft ? (
            <form className="mt-3" onSubmit={stage}>
              <Label>
                渠道
                <FieldSelect
                  name="channel"
                  value={activeChannel}
                  onChange={(e) => setChannel(e.target.value as NotifyChannel)}
                >
                  {channels.map((key) => (
                    <FieldOption value={key} key={key}>
                      {integrationNames[key]}
                    </FieldOption>
                  ))}
                </FieldSelect>
              </Label>
              <Label>
                收件地址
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
                    主题
                    <Input name="subject" required maxLength={120} />
                  </Label>
                  <Label>
                    正文
                    <Textarea name="body" required maxLength={3000} />
                  </Label>
                </>
              ) : (
                <Label>
                  短信模板参数（按模板顺序，每行一项）
                  <Textarea name="parameters" maxLength={264} />
                </Label>
              )}
              <Button>预览发送内容</Button>
            </form>
          ) : (
            <div className="panel mt-3">
              <h3>{draft.attempted ? '通知提交记录' : '核对通知内容'}</h3>
              <p>
                {integrationNames[draft.channel]} · <strong>{draft.payload.recipient}</strong>
              </p>
              {draft.payload.subject && <p className="mt-2 font-semibold">{draft.payload.subject}</p>}
              <p className="mt-2 whitespace-pre-wrap [overflow-wrap:anywhere] text-sm">
                {draft.payload.body ?? draft.payload.parameters?.join('\n') ?? ''}
              </p>
              {draft.attempted && (
                <p className="mt-2 break-all text-xs text-muted-foreground">
                  提交编号 {draft.payload.requestId}
                </p>
              )}
              {outcome && <StatusAlert>{deliveryLabels[outcome] ?? outcome}</StatusAlert>}
              {!draft.attempted && needsCode && (
                <Label>
                  当前验证器验证码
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
                    确认发送
                  </Button>
                ) : (
                  <Button type="button" variant="outline" disabled={pending} onClick={check}>
                    <RefreshCw />
                    查询提交状态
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
                  关闭
                </Button>
              </div>
            </div>
          )}
        </div>
      )}
    </Panel>
  );
}
