// 读取并更新工作区所用的语言状态。
import { z } from 'zod';
import { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { createConsoleI18n } from './i18n';
import {
  getLocalization,
  getProfileLocale,
  getTenantLocalization,
  setProfileLocale,
} from '@/generated/endpoints/configuration/configuration';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';

const settingsSchema = z.object({
  locale: z.string(),
  locales: z.array(z.object({ key: z.string(), label: z.string() })),
});
const messagesSchema = z.object({ messages: z.record(z.string(), z.string()) });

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
  const activeLocale =
    (choice && choice.account === account ? choice.locale : null) || profileLocale.data?.locale || 'zh-CN';
  const tenant = base ? tenantFromBase(base) : null;
  const translations = useGeneratedResource(
    enabled
      ? tenant
        ? operationPath('getTenantLocalization', { tenant }, { locale: activeLocale })
        : operationPath('getLocalization', undefined, { locale: activeLocale })
      : null,
    async (signal) =>
      messagesSchema.parse(
        await (tenant
          ? getTenantLocalization(tenant, { locale: activeLocale }, { signal })
          : getLocalization({ locale: activeLocale }, { signal })),
      ),
    { revision, staleTime: 60_000 },
  );
  const messages = translations.data?.messages;
  const instance = useMemo(
    () => createConsoleI18n(activeLocale, messages),
    [activeLocale, messages, base, account],
  );
  const { i18n: scopedI18n } = useTranslation('console', { i18n: instance, useSuspense: false });
  // The same locale may receive a new tenant dictionary; use the current
  // instance, not a fixed translator cached for the previous dictionary.
  /**
   * 在当前租户的 console 命名空间查找翻译，缺少词条时使用调用方文案。
   * @param key - 要查询的翻译键。
   * @param fallback - 当前词条缺失时使用的文案。
   * @returns 当前语言下的显示文本。
   */
  const t = (key: string, fallback: string) => scopedI18n.t(key, { ns: 'console', defaultValue: fallback });
  useEffect(() => {
    if (enabled) document.documentElement.lang = activeLocale;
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
  return { activeLocale, profileLocale, t, change };
}
