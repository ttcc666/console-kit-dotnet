// 根据工作区语言资源创建控制台使用的翻译实例。
import { createInstance } from 'i18next';

const shell: Record<string, Record<string, string>> = {
  'zh-CN': {
    'nav.workspace': '工作空间',
    'nav.dashboard': '租户概览',
    'nav.tenant-picker': '选择租户',
    'nav.platform': '平台',
    'nav.tools': '工具',
    'label.locale': '界面语言',
    'auth.login': '登录',
    'auth.email': '邮箱',
    'auth.password': '密码',
  },
  'en-US': {
    'nav.workspace': 'Workspace',
    'nav.dashboard': 'Workspace overview',
    'nav.tenant-picker': 'Choose a tenant',
    'nav.platform': 'Platform',
    'nav.tools': 'Tools',
    'nav.group-organization': 'Organization & access',
    'nav.group-messages': 'Notifications & announcements',
    'nav.group-resources': 'Data & files',
    'nav.group-settings': 'System settings',
    'nav.group-operations': 'Operations & audit',
    'nav.group-other': 'Other modules',
    'label.locale': 'Language',
    'auth.login': 'Sign in',
    'auth.email': 'Email',
    'auth.password': 'Password',
  },
};

/**
 * 为当前语言和租户消息字典创建独立实例，防止字典在租户之间共享。
 * @param language - 当前语言标识。
 * @param messages - 仅当前工作区可使用的消息字典。
 * @returns 使用 console 命名空间的 i18next 实例。
 */
export function createConsoleI18n(language: string, messages?: Record<string, string>) {
  // Resource objects belong to this tenant view. Never merge remote overrides
  // into an application-wide singleton that another tenant could inherit.
  const instance = createInstance();
  void instance.init({
    lng: language,
    fallbackLng: 'zh-CN',
    defaultNS: 'console',
    keySeparator: false,
    nsSeparator: false,
    initAsync: false,
    showSupportNotice: false,
    interpolation: { escapeValue: false, skipOnVariables: true },
    resources: {
      'zh-CN': { console: shell['zh-CN'] },
      [language]: { console: { ...shell[language], ...messages } },
    },
  });
  return instance;
}
