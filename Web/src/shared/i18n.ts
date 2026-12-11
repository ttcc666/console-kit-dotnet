// 根据工作区语言资源创建控制台使用的翻译实例。
import { createInstance } from 'i18next';
import { DEFAULT_LOCALE, localeBundles, matchLocaleKey } from '@/locales';

const statusCodes: Record<number, string> = {
  400: 'validation_failed',
  401: 'unauthenticated',
  403: 'forbidden',
  404: 'not_found',
  409: 'conflict',
  412: 'version_conflict',
  413: 'payload_too_large',
  428: 'precondition_required',
  429: 'rate_limit',
  500: 'internal_error',
  503: 'unavailable',
};

export function detectLocale(preferences = globalThis.navigator?.languages ?? []) {
  for (const locale of preferences) {
    const matched = matchLocaleKey(locale);
    if (matched) return matched;
  }
  return DEFAULT_LOCALE;
}

let errorLocale = detectLocale();

export function setErrorLocale(locale: string) {
  errorLocale = locale;
}

export function translateApiError(code: string | undefined, status: number, args?: Record<string, unknown>) {
  const activeLocale = matchLocaleKey(errorLocale) ?? DEFAULT_LOCALE;
  const dictionary = localeBundles[activeLocale].errors;
  const key = `error.${code ?? statusCodes[status] ?? 'request_failed'}`;
  const message = dictionary[key] ?? (code ? key : dictionary['error.request_failed']);
  return Object.entries(args ?? {}).reduce(
    (text, [name, value]) => text.replaceAll(`{{${name}}}`, String(value)),
    message,
  );
}

/**
 * 为当前语言和租户消息字典创建独立实例，防止字典在租户之间共享。
 * @param language - 当前语言标识。
 * @param messages - 仅当前工作区可使用的消息字典。
 * @returns 使用 console 命名空间的 i18next 实例。
 */
export function createConsoleI18n(language: string, messages?: Record<string, string>) {
  // Resource objects belong to this tenant view. Never merge remote overrides
  // into an application-wide singleton that another tenant could inherit.
  const baseKey = matchLocaleKey(language) ?? DEFAULT_LOCALE;
  const base = localeBundles[baseKey];
  const resources: Record<string, { console: Record<string, string>; errors: Record<string, string> }> =
    Object.fromEntries(
      Object.entries(localeBundles).map(([code, bundle]) => [
        code,
        { console: bundle.console, errors: bundle.errors },
      ]),
    );
  resources[language] = {
    console: { ...base.console, ...messages },
    errors: base.errors,
  };

  const instance = createInstance();
  void instance.init({
    lng: language,
    fallbackLng: false,
    defaultNS: 'console',
    keySeparator: false,
    nsSeparator: false,
    initAsync: false,
    showSupportNotice: false,
    interpolation: { escapeValue: false, skipOnVariables: true },
    resources,
  });
  return instance;
}

export function createTranslator(language: string, messages?: Record<string, string>) {
  const instance = createConsoleI18n(language, messages);
  return (key: string, args?: Record<string, unknown>) => instance.t(key, { ns: 'console', ...args });
}
