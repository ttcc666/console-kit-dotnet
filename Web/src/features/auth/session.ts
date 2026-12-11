// 读取当前会话，并用类型区分已登录与未登录状态。
import { useState, useEffect, useCallback, useRef } from 'react';
import * as api from './api';
import { ApiError, asError } from '@/shared/api/client';
import { translateApiError } from '@/shared/i18n';
import { resetApiQueries } from '@/shared/api/query';

/**
 * 启动身份和 MFA 查询，订阅会话过期与安全复查事件；卸载时移除监听并丢弃迟到的结果。
 * @returns 身份、安全状态、忙闲与错误信息，以及登录、登出和刷新操作。
 */
export function useSession() {
  const [me, setMe] = useState<api.Identity | null | undefined>(undefined),
    [security, setSecurity] = useState<api.SecurityStatus | null>(null),
    [runtimeOptions, setRuntimeOptions] = useState<Partial<api.SessionOptions>>({});
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null),
    [landingTenant, setLandingTenant] = useState('');
  const [error, setError] = useState(
    new URLSearchParams(location.search).has('authError') ? translateApiError('sso_incomplete', 0) : '',
  );
  const [info, setInfo] = useState(''),
    [pending, setPending] = useState(false);
  const task = useRef(false),
    generation = useRef(0);
  /**
   * 依次查询 MFA 和账号信息，用代次判定防止旧响应覆盖新身份。
   * @returns 异步操作结束时完成的 Promise。
   */
  const refreshSecurity = useCallback(async () => {
    const sequence = ++generation.current;
    const status = await api.securityStatus();
    const user = await api.identity();
    if (generation.current === sequence) {
      setSecurity(status);
      setMe(user);
    }
  }, []);
  /**
   * 加载 CSRF 配置与身份信息；身份查询返回 401 时转入未登录状态，其余失败继续传播。
   * @returns 异步操作结束时完成的 Promise。
   */
  const start = useCallback(async () => {
    const sequence = ++generation.current;
    const opts = await api.sessionOptions();
    if (generation.current !== sequence) return;
    setRuntimeOptions(opts);
    try {
      // /me may report an MFA-pending identity, without exposing tenant data.
      const user = await api.identity();
      const status = await api.securityStatus();
      if (generation.current === sequence) {
        setMe(user);
        setSecurity(status);
      }
    } catch (e) {
      if (!(e instanceof ApiError) || e.status !== 401) throw e;
      if (generation.current === sequence) {
        setMe(null);
        setSecurity(null);
      }
    }
  }, []);
  /**
   * 使正在进行的身份读取过期，并清除账号、恢复码、目标租户和 API 缓存。
   */
  const clear = useCallback(() => {
    generation.current++;
    resetApiQueries();
    setMe(null);
    setSecurity(null);
    setLandingTenant('');
    setRecoveryCodes(null);
  }, []);
  // 初次挂载时读取身份并监听会话失效事件；卸载后使在途请求的代次失效并撤销监听。
  useEffect(() => {
    start().catch((e) => {
      clear();
      setError(asError(e).message);
    });
    /**
     * 处理会话结束事件，清空认证状态、显示原因并尝试重新读取 CSRF 配置。
     * @param e - 会话结束事件，可携带需要展示给用户的说明。
     */
    function ended(e: Event) {
      clear();
      setError((e as CustomEvent<string>).detail || translateApiError('session_expired', 401));
      api.sessionOptions().catch(() => {});
    }
    /**
     * 响应安全复查事件，读取最新 MFA 状态并把失败原因显示给用户。
     */
    function recheck() {
      refreshSecurity().catch((e) => setError(asError(e).message));
    }
    window.addEventListener('ck:session-ended', ended);
    window.addEventListener('ck:security-check', recheck);
    return () => {
      generation.current++;
      window.removeEventListener('ck:session-ended', ended);
      window.removeEventListener('ck:security-check', recheck);
    };
  }, [start, refreshSecurity, clear]);
  /**
   * 同时只执行一个会话操作，统一管理忙状态、异常提示及结束后的解锁。
   * @param run - 需要串行等待完成的会话操作。
   * @returns 异步操作结束时完成的 Promise。
   */
  async function action(run: () => Promise<unknown>) {
    if (task.current) return;
    task.current = true;
    setError('');
    setInfo('');
    setPending(true);
    try {
      await run();
    } catch (e) {
      setError(asError(e).message);
    } finally {
      task.current = false;
      setPending(false);
    }
  }
  /**
   * 刷新 CSRF 令牌后提交凭据，再读取登录后的账号信息。
   * @param data - 当前操作准备提交的表单或记录数据。
   * @returns 负责忙状态与失败提示的操作 Promise。
   */
  function login(data: api.LoginInput) {
    return action(async () => {
      await api.sessionOptions();
      await api.login(data);
      await start();
    });
  }
  /**
   * 根据范围登出后清空本地身份，并重新加载匿名会话配置。
   * @param all - 为真时注销账号的所有会话，默认只注销当前会话；默认值为 false。
   * @returns 负责登出与会话重载的操作 Promise。
   */
  function leave(all = false) {
    return action(async () => {
      await api.logout(all);
      clear();
      await start();
    });
  }
  /**
   * 在当前会话已被撤销时清理缓存，再重新读取身份。
   * @returns 异步操作结束时完成的 Promise。
   */
  async function sessionSignedOut() {
    clear();
    await start();
  }
  const secured =
    !!security && (!security.mfaEnabled || (!security.required && !security.enrolled) || security.verified);
  return {
    me,
    security,
    secured,
    runtimeOptions,
    recoveryCodes,
    setRecoveryCodes,
    landingTenant,
    setLandingTenant,
    error,
    info,
    setInfo,
    pending,
    refreshSecurity,
    start,
    action,
    login,
    leave,
    sessionSignedOut,
  };
}

export type Session = ReturnType<typeof useSession>;
export type SignedInSession = Session & { me: api.Identity; security: api.SecurityStatus };
