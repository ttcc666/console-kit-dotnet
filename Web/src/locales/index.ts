// 集中注册前端内置语言包；新增语言只需增加目录并在 localeBundles 登记。
import zhCNAuthShell from './zh-CN/auth-shell.json';
import zhCNConfiguration from './zh-CN/configuration.json';
import zhCNConsole from './zh-CN/console.json';
import zhCNErrors from './zh-CN/errors.json';
import zhCNFiles from './zh-CN/files.json';
import zhCNIntegrations from './zh-CN/integrations.json';
import zhCNOperations from './zh-CN/operations.json';
import zhCNRealtime from './zh-CN/realtime.json';
import zhCNTenancy from './zh-CN/tenancy.json';
import enUSAuthShell from './en-US/auth-shell.json';
import enUSConfiguration from './en-US/configuration.json';
import enUSConsole from './en-US/console.json';
import enUSErrors from './en-US/errors.json';
import enUSFiles from './en-US/files.json';
import enUSIntegrations from './en-US/integrations.json';
import enUSOperations from './en-US/operations.json';
import enUSRealtime from './en-US/realtime.json';
import enUSTenancy from './en-US/tenancy.json';

export interface LocaleBundle {
  console: Record<string, string>;
  errors: Record<string, string>;
}

export const DEFAULT_LOCALE = 'zh-CN';

const merge = (...modules: Record<string, string>[]): Record<string, string> =>
  Object.assign({}, ...modules);

export const localeBundles: Record<string, LocaleBundle> = {
  'zh-CN': {
    console: merge(
      zhCNConsole,
      zhCNFiles,
      zhCNOperations,
      zhCNConfiguration,
      zhCNTenancy,
      zhCNAuthShell,
      zhCNRealtime,
      zhCNIntegrations,
    ),
    errors: zhCNErrors,
  },
  'en-US': {
    console: merge(
      enUSConsole,
      enUSFiles,
      enUSOperations,
      enUSConfiguration,
      enUSTenancy,
      enUSAuthShell,
      enUSRealtime,
      enUSIntegrations,
    ),
    errors: enUSErrors,
  },
};

const supportedKeys = Object.keys(localeBundles);

export function matchLocaleKey(candidate: string | undefined): string | null {
  if (!candidate) return null;
  const exact = supportedKeys.find((key) => key.toLowerCase() === candidate.toLowerCase());
  if (exact) return exact;
  const primary = candidate.toLowerCase().split('-')[0];
  return supportedKeys.find((key) => key.toLowerCase().split('-')[0] === primary) ?? null;
}
