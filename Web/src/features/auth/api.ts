// 定义登录流程的响应模型与认证接口调用，集中校验服务端返回值。
import type { Translator } from '@/shared/workspace-context';
import { getCsrf } from '@/generated/endpoints/foundation/foundation';
import {
  changePassword,
  confirmMfaEnrollment,
  confirmPasswordReset,
  getCurrentUser,
  getMfaStatus,
  getPlatformSecuritySettings,
  getProfile,
  listSessions,
  login as loginCall,
  logout as logoutCall,
  requestPasswordReset,
  revokeAllSessions,
  revokeSession,
  rotateRecoveryCodes,
  startMfaEnrollment,
  updatePlatformSecuritySettings,
  updateProfile,
  updateProfileContact,
  verifyMfa,
} from '@/generated/endpoints/identity/identity';
import type {
  ChangePasswordInput,
  ContactUpdateInput,
  ListSessionsParams,
  ProfileUpdateInput,
} from '@/generated/model';
import {
  acceptInvitation as acceptInvite,
  claimOnboarding,
  completeOnboarding,
} from '@/generated/endpoints/tenancy/tenancy';
import { pageSchema } from '@/shared/api/contracts';
import { z } from 'zod';
import { setCsrf } from '@/shared/api/client';
import { resetApiQueries } from '@/shared/api/query';

export const csrfSchema = z.object({
  token: z.string(),
  passwordMinLength: z.number().int(),
  passwordMaxLength: z.number().int(),
  heartbeatSeconds: z.number().int(),
  oidc: z.boolean(),
  wechatOAuth: z.boolean(),
});
export const tenantSchema = z.object({
  id: z.string(),
  name: z.string(),
  owner: z.number().int(),
});
export const identitySchema = z.object({ email: z.string(), tenants: z.array(tenantSchema) });
export const securitySchema = z.object({
  mfaEnabled: z.boolean(),
  required: z.boolean(),
  enrolled: z.boolean(),
  verified: z.boolean(),
  recent: z.boolean(),
  platformAdmin: z.boolean(),
});
export const platformSecuritySettingsSchema = z.object({
  mfaRequired: z.boolean(),
});
export function createLoginSchema(t: Translator = (key) => key) {
  return z.object({
    email: z.email(t('auth.validation.email_invalid')),
    password: z
      .string()
      .min(1, t('auth.validation.password_required'))
      .max(20, t('auth.validation.password_max')),
  });
}
export function createResetRequestSchema(t: Translator = (key) => key) {
  return z.object({
    email: z.email(t('auth.validation.email_invalid')),
  });
}
export function createResetPasswordSchema(t: Translator = (key) => key, min = 8, max = 20) {
  return z.object({
    password: z
      .string()
      .min(1, t('auth.validation.password_required'))
      .min(min, t('auth.validation.password_range', { min, max }))
      .max(max, t('auth.validation.password_range', { min, max })),
  });
}
export const loginSchema = createLoginSchema();
const joinedSchema = z.object({ tenant: z.string() });
export const profileSchema = z.object({
  id: z.string(),
  email: z.string(),
  displayName: z.string(),
  phone: z.string(),
  avatarUrl: z.string(),
});
export const sessionItemSchema = z.object({
  id: z.string(),
  current: z.boolean(),
  client: z.string(),
  createdAt: z.string(),
  lastSeenAt: z.string(),
  expiresAt: z.string(),
});
export const sessionPageSchema = pageSchema(sessionItemSchema);

export type SessionOptions = z.infer<typeof csrfSchema>;
export type Identity = z.infer<typeof identitySchema>;
export type SecurityStatus = z.infer<typeof securitySchema>;
export type LoginInput = z.infer<typeof loginSchema>;
export type ProfileInfo = z.infer<typeof profileSchema>;
export type SessionItem = z.infer<typeof sessionItemSchema>;
export type SessionPage = z.infer<typeof sessionPageSchema>;
export type { ChangePasswordInput, ContactUpdateInput, ListSessionsParams, ProfileUpdateInput };

/**
 * 读取当前登录账号的个人资料并按契约校验。
 */
export async function fetchProfile(signal?: AbortSignal) {
  return profileSchema.parse(await getProfile({ signal }));
}

/**
 * 更新当前账号的显示名称与头像地址。
 */
export async function saveProfile(input: ProfileUpdateInput) {
  return profileSchema.parse(await updateProfile(input));
}

/**
 * 更新当前账号的联系邮箱与手机号。
 */
export async function saveContact(input: ContactUpdateInput) {
  return profileSchema.parse(await updateProfileContact(input));
}

/**
 * 修改当前账号密码。
 */
export function updatePassword(input: ChangePasswordInput) {
  return changePassword(input);
}

/**
 * 分页查询当前账号的活动会话并按契约校验。
 */
export async function fetchSessions(params: ListSessionsParams, signal?: AbortSignal) {
  return sessionPageSchema.parse(await listSessions(params, { signal }));
}

/**
 * 注销指定的活动会话。
 */
export function revokeUserSession(id: string) {
  return revokeSession(id);
}

/**
 * 获取会话启动配置，校验响应并更新后续写请求使用的 CSRF 令牌。
 * @returns 通过校验的配置，包括凭据策略与功能开关。
 * @throws 接口拒绝请求或响应与约定的数据结构不符时，返回的 Promise 被拒绝。
 */
export async function sessionOptions() {
  const options = csrfSchema.parse(await getCsrf());
  setCsrf(options.token);
  return options;
}
/**
 * 获取当前账号信息，并按身份契约验证服务端响应。
 * @returns 通过校验的身份数据。
 * @throws 接口拒绝请求或响应与约定的数据结构不符时，返回的 Promise 被拒绝。
 */
export const identity = async () => identitySchema.parse(await getCurrentUser());
/**
 * 读取当前会话的 MFA 状态，并按安全状态契约校验响应。
 * @returns 通过校验的安全状态。
 * @throws 接口拒绝请求或响应与约定的数据结构不符时，返回的 Promise 被拒绝。
 */
export const securityStatus = async () => securitySchema.parse(await getMfaStatus());
/**
 * 清空先前账号的查询缓存，再用邮箱和密码发起登录。
 * @param credentials - 已校验的邮箱和密码。
 * @returns 异步操作结束时完成的 Promise。
 */
export async function login(credentials: LoginInput) {
  resetApiQueries();
  await loginCall(credentials);
}
/**
 * 根据范围请求撤销全部会话或仅退出当前会话。
 * @param all - 为真时撤销全部会话，为假时退出当前会话。
 * @returns 所选退出请求的 Promise。
 */
export const logout = (all: boolean) => (all ? revokeAllSessions() : logoutCall());
/**
 * 向密码重置接口提交账号邮箱。
 * @param email - 申请重置密码的账号邮箱。
 * @returns 重置请求的 Promise。
 */
export const resetRequest = (email: string) => requestPasswordReset({ email });
/**
 * 以重置令牌换取新密码生效。
 * @param token - 从服务端签发链接中取得的一次性令牌。
 * @param password - 提交给服务端验证或设置的密码。
 * @returns 确认重置请求的 Promise。
 */
export const resetConfirm = (token: string, password: string) => confirmPasswordReset({ token, password });
/**
 * 提交邀请令牌，省略的密码以 null 发送；校验成功响应中的租户信息。
 * @param token - 从服务端签发链接中取得的一次性令牌。
 * @param password - 提交给服务端验证或设置的密码。
 * @returns 已接受邀请的租户结果。
 * @throws 接口拒绝请求或响应与约定的数据结构不符时，返回的 Promise 被拒绝。
 */
export const acceptInvitation = async (token: string, password?: string) =>
  joinedSchema.parse(await acceptInvite({ token, password: password ?? null }));
/**
 * 提交租户认领令牌和可选密码。
 * @param token - 从服务端签发链接中取得的一次性令牌。
 * @param password - 提交给服务端验证或设置的密码。
 * @returns 认领请求的 Promise。
 */
export const claimTenant = (token: string, password?: string) =>
  claimOnboarding({ token, password: password || null });
/**
 * 使用开户令牌完成入驻并校验返回的租户标识。
 * @param token - 从服务端签发链接中取得的一次性令牌。
 * @returns 已完成入驻的租户结果。
 * @throws 接口拒绝请求或响应与约定的数据结构不符时，返回的 Promise 被拒绝。
 */
export const completeTenant = async (token: string) =>
  joinedSchema.parse(await completeOnboarding({ token }));

const mfaStartSchema = z.object({ secret: z.string(), uri: z.string() });
const recoverySchema = z.object({ recoveryCodes: z.array(z.string()) });
export type MfaEnrollmentStart = z.infer<typeof mfaStartSchema>;

/** 开始绑定认证器 MFA，返回 Base32 密钥与 URI。 */
export async function startEnrollment(password: string) {
  return mfaStartSchema.parse(await startMfaEnrollment({ password }));
}

/** 确认首次绑定的验证码，并返回一次性恢复码列表。 */
export async function confirmEnrollment(code: string) {
  return recoverySchema.parse(await confirmMfaEnrollment({ code }));
}

/** 在当前会话中校验 MFA 验证码或恢复码。 */
export function verifySecurityCode(code: string) {
  return verifyMfa({ code });
}

/** 重新生成一次性恢复码。 */
export async function rotateRecovery(code: string) {
  return recoverySchema.parse(await rotateRecoveryCodes({ code }));
}

/** 读取平台级 MFA 安全策略开关。 */
export async function fetchPlatformSecuritySettings(signal?: AbortSignal) {
  return platformSecuritySettingsSchema.parse(await getPlatformSecuritySettings({ signal }));
}

/** 更新平台级 MFA 安全策略开关。 */
export async function savePlatformSecuritySettings(mfaRequired: boolean) {
  return platformSecuritySettingsSchema.parse(await updatePlatformSecuritySettings({ mfaRequired }));
}
