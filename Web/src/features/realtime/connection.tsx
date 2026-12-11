// 管理工作区 SignalR 连接及其事件订阅，向页面报告连接状态。
import { useEffect, useState } from 'react';
import type { HubConnection } from '@microsoft/signalr';
import { Badge } from '@/components/ui/badge';
import { esc } from '@/shared/admin';
import { useTranslator } from '@/shared/workspace-context';

type HubState = 'idle' | 'connecting' | 'connected' | 'offline';

export function useConsoleHub({
  tenant,
  active,
  onAnnouncement,
  onForcedOut,
  heartbeatSeconds,
}: {
  tenant: string;
  active: boolean;
  onAnnouncement?: () => void;
  onForcedOut?: () => void;
  heartbeatSeconds?: number;
}) {
  const [state, setState] = useState<HubState>('idle');
  // 按租户建立连接并启动秒级心跳；依赖变化时先清理旧连接、心跳和重试计时器。
  useEffect(() => {
    if (!active || !tenant || !heartbeatSeconds) {
      setState('idle');
      return;
    }
    // 切换租户或卸载后，旧连接的异步回调需要停止更新当前页面。
    let done = false;
    let connection: HubConnection | undefined;
    let retry: ReturnType<typeof setTimeout> | undefined;
    let timer: ReturnType<typeof setInterval> | undefined;
    /**
     * 只对已连接且仍有效的 Hub 上报心跳；允许临时断网导致的心跳失败。
     */
    function beat() {
      if (!done && connection?.state === 'Connected') connection.invoke('Heartbeat').catch(() => {});
    }
    /**
     * 按需加载 SignalR，建立当前租户连接并注册公告与强制退出事件。
     * @returns 异步操作结束时完成的 Promise。
     */
    async function start() {
      if (done) return;
      setState('connecting');
      try {
        if (!connection) {
          const signalr = await import('@microsoft/signalr');
          if (done) return;
          connection = new signalr.HubConnectionBuilder()
            .withUrl('/hubs/admin?tenant=' + esc(tenant))
            .withAutomaticReconnect([0, 2000, 5000, 15000])
            .configureLogging(signalr.LogLevel.None)
            .build();
          connection.on('announcementChanged', () => {
            if (!done) onAnnouncement?.();
          });
          connection.on('forcedSignOut', () => {
            if (!done) onForcedOut?.();
          });
          connection.onreconnecting(() => {
            if (!done) setState('connecting');
          });
          connection.onreconnected(() => {
            if (!done) {
              setState('connected');
              beat();
              onAnnouncement?.();
            }
          });
          connection.onclose(() => {
            if (!done) {
              setState('offline');
              retry = setTimeout(start, 15000);
            }
          });
        }
        await connection.start();
        if (!done) {
          setState('connected');
          beat();
          onAnnouncement?.();
        }
      } catch {
        if (!done) {
          setState('offline');
          retry = setTimeout(start, 15000);
        }
      }
    }
    start();
    timer = setInterval(beat, heartbeatSeconds * 1000);
    return () => {
      done = true;
      clearInterval(timer);
      clearTimeout(retry);
      connection?.stop().catch(() => {});
    };
  }, [tenant, active, onAnnouncement, onForcedOut, heartbeatSeconds]);
  return state;
}
/**
 * 将连接状态映射为徽标及提示文字，空闲时隐藏。
 * @param props - 由调用方提供的组件参数。
 * @param props.state - 当前状态快照。
 * @returns 状态徽标或 null。
 */
export function LiveState({ state }: { state: HubState }) {
  const t = useTranslator();
  if (state === 'idle') return null;
  const message: Record<Exclude<HubState, 'idle'>, string> = {
    connected: t('realtime.state.connected'),
    connecting: t('realtime.state.connecting'),
    offline: t('realtime.state.offline'),
  };
  return (
    <Badge variant="outline" className="hidden shrink-0 gap-1.5 sm:inline-flex" role="status">
      <span
        className={
          'size-2 rounded-full ' +
          (state === 'connected' ? 'bg-emerald-500' : state === 'offline' ? 'bg-rose-500' : 'bg-amber-500')
        }
      />
      {message[state]}
    </Badge>
  );
}
