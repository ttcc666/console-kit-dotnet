// 读取并更新工作区所用的语言状态。
import { z } from 'zod';
import { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { createConsoleI18n, detectLocale } from './i18n';
import {
  getLocalization,
  getProfileLocale,
  getTenantLocalization,
  setProfileLocale,
} from '@/generated/endpoints/configuration/configuration';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { setApiLocale } from '@/shared/api/client';
import type { Translator } from '@/shared/workspace-context';

const settingsSchema = z.object({
  locale: z.string(),
  isExplicit: z.boolean(),
  locales: z.array(z.object({ key: z.string(), label: z.string() })),
});
const messagesSchema = z.object({
  locale: z.string(),
  locales: z.array(z.object({ key: z.string(), label: z.string() })).optional(),
  messages: z.record(z.string(), z.string()),
});

/**
 * 合并账号语言偏好及当前租户字典，启用时同步 HTML 的 lang 属性。
 * @param options - 本次调用的配置。
 * @param options.enabled - 是否启用请求及文档语言同步，默认 true。
 * @param options.account - 用于隔离个人偏好或字典的账号。
 * @param options.base - 租户 API 基础路径，缺省时加载平台字典。
 * @param options.revision - 外部数据修订号，变化时触发同路径重新读取，默认 0。
 * @returns 生效语言、偏好查询、翻译和保存语言的方法。
 */
export function useLocale({
  enabled = true,
  account,
  base,
  revision = 0,
}: {
  enabled?: boolean;
  account?: string;
  base?: string | null;
  revision?: number;
}) {
  const [choice, setChoice] = useState<{ account?: string; locale: string } | null>(null);
  const profileLocale = useGeneratedResource(
    enabled && account ? operationPath('getProfileLocale') : null,
    async (signal) => settingsSchema.parse(await getProfileLocale({ signal })),
    { staleTime: 60_000 },
  );
  const preferredLocale =
    (choice && choice.account === account ? choice.locale : null) ||
    (profileLocale.data?.isExplicit ? profileLocale.data.locale : null);
  const requestedLocale = preferredLocale || (base ? undefined : detectLocale());
  const tenant = base ? tenantFromBase(base) : null;
  const translations = useGeneratedResource(
    enabled
      ? tenant
        ? operationPath('getTenantLocalization', { tenant }, { locale: requestedLocale })
        : operationPath('getLocalization', undefined, { locale: requestedLocale })
      : null,
    async (signal) =>
      messagesSchema.parse(
        await (tenant
          ? getTenantLocalization(tenant, requestedLocale ? { locale: requestedLocale } : undefined, {
              signal,
            })
          : getLocalization({ locale: requestedLocale }, { signal })),
      ),
    { revision, staleTime: 60_000 },
  );
  const activeLocale = preferredLocale || translations.data?.locale || detectLocale();
  const messages = translations.data?.messages;
  const instance = useMemo(
    () => createConsoleI18n(activeLocale, messages),
    [activeLocale, messages, base, account],
  );
  const { i18n: scopedI18n } = useTranslation('console', { i18n: instance, useSuspense: false });
  // The same locale may receive a new tenant dictionary; use the current
  // instance, not a fixed translator cached for the previous dictionary.
  /**
   * 在当前租户的 console 命名空间查找翻译；缺失词条时直接返回键名。
   * @param key - 要查询的翻译键。
   * @returns 当前语言下的显示文本。
   */
  const t = (key: string, args?: Record<string, unknown>) => scopedI18n.t(key, { ns: 'console', ...args });
  useEffect(() => {
    if (enabled) {
      document.documentElement.lang = activeLocale;
      setApiLocale(activeLocale);
    }
  }, [enabled, activeLocale]);
  /**
   * 保存个人语言偏好，成功后更新本地选择并重新读取服务端设置。
   * @param locale - 要保存到个人资料的语言标识。
   * @returns 偏好已保存且已发起刷新的 Promise。
   */
  async function change(locale: string) {
    await setProfileLocale({ locale });
    setChoice({ account, locale });
    profileLocale.reload();
  }
  const supportedLocales = profileLocale.data?.locales ?? translations.data?.locales ?? [];
  return { activeLocale, supportedLocales, profileLocale, t, change };
}

export function menuNodeLabel(
  node: { label: string; labelKey?: string | null; labels?: Record<string, string> | null },
  activeLocale: string,
  t: Translator,
) {
  const custom = node.labels?.[activeLocale];
  if (custom) return custom;
  return node.labelKey ? t(node.labelKey) : node.label;
}

export function pageRouteLabel(key: string, t: Translator) {
  return t(`nav.${key === 'overview' ? 'dashboard' : key}`);
}

export function pageActionLabel(routeKey: string | null | undefined, actionKey: string, t: Translator) {
  return routeKey ? t(`pageAction.${routeKey}.${actionKey}`) : actionKey;
}
