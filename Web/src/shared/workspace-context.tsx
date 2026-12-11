// 在 shared 层提供工作区上下文，避免功能页面依赖 app 层或透传大尺寸属性袋。
import { createContext, useContext } from 'react';
import type { Resource } from '@/shared/api/query';

export type WorkspaceModule = {
  key: string;
  label: string;
  visible: boolean;
  editable: boolean;
  order: number;
};

export type WorkspaceNav = {
  owner: boolean;
  nodeIds: string[];
  operationIds: string[];
  legacyOperationIds: string[];
  modules: WorkspaceModule[];
  additionalPages: string[];
  grants: string[];
};

export type WorkspaceSecurity = {
  mfaEnabled: boolean;
  required: boolean;
  enrolled: boolean;
  verified: boolean;
  recent: boolean;
  platformAdmin: boolean;
};

export type WorkspaceIntegrationStatus = {
  mail: boolean;
  sms: boolean;
  wechatMini: boolean;
  wechatOAuth: boolean;
  wechatPay: boolean;
  docs: boolean;
};

export type WorkspaceSession = {
  me: {
    email: string;
    tenants: { id: string; name: string; owner: number }[];
    impersonatedBy?: string | null;
  };
  security: WorkspaceSecurity;
  runtimeOptions?: {
    passwordMinLength?: number;
    passwordMaxLength?: number;
  };
  pending: boolean;
  action: (task: () => Promise<void>) => Promise<void>;
  leave: (all?: boolean) => Promise<void>;
  refreshSecurity: () => Promise<void>;
  setRecoveryCodes: (codes: string[] | null) => void;
  sessionSignedOut: () => Promise<void>;
};

export type WorkspaceLocale = {
  activeLocale: string;
  supportedLocales: { key: string; label: string }[];
  profileLocale: Resource<{ locale: string; locales: { key: string; label: string }[] }>;
  t: (key: string, args?: Record<string, unknown>) => string;
  change: (locale: string) => Promise<void>;
};

export type WorkspaceValue = {
  base: string | null;
  tenant: string;
  nav: WorkspaceNav | null;
  heading: string;
  editable: boolean;
  t: (key: string, args?: Record<string, unknown>) => string;
  liveRevision: number;
  security: WorkspaceSecurity;
  refreshSecurity: (reload?: boolean) => Promise<void>;
  refreshNavigation: () => void;
  refreshLocale: () => void;
  goHome: () => void;
  session: WorkspaceSession;
  locale: WorkspaceLocale;
  tenantPageHref: (key: string) => string | undefined;
  integrationStatus: Resource<WorkspaceIntegrationStatus>;
};

const WorkspaceContext = createContext<WorkspaceValue | null>(null);

export const WorkspaceProvider = WorkspaceContext.Provider;

/**
 * 读取当前工作区上下文；必须在 WorkspaceProvider 内部调用。
 * @returns 完整工作区上下文状态与操作。
 */
export function useWorkspace(): WorkspaceValue {
  const value = useContext(WorkspaceContext);
  if (!value) throw new Error('useWorkspace must be used inside WorkspaceProvider.');
  return value;
}

export type Translator = WorkspaceValue['t'];

const TranslatorContext = createContext<Translator | null>(null);

export const TranslatorProvider = TranslatorContext.Provider;

/**
 * 读取当前作用域名下的统一翻译函数；必须在 TranslatorProvider 内部调用。
 */
export function useTranslator(): Translator {
  const value = useContext(TranslatorContext);
  if (!value) throw new Error('useTranslator must be used inside TranslatorProvider.');
  return value;
}

/**
 * 读取已选定租户的工作区上下文，保证 base 与 nav 非空。
 * @returns 含非空租户基础路径与租户授权上下文的工作区值。
 */
export function useTenantWorkspace(): WorkspaceValue & { base: string; nav: WorkspaceNav } {
  const value = useWorkspace();
  if (!value.base || !value.nav) throw new Error('useTenantWorkspace requires an active tenant workspace.');
  return { ...value, base: value.base, nav: value.nav };
}
