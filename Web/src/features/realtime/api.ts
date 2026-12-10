// 定义实时模块中仪表盘、公告及在线会话的请求响应契约，集中校验服务端返回值。
import { verifyMfa } from '@/generated/endpoints/identity/identity';
import {
  deleteAnnouncement,
  forceOffline,
  getDashboard,
  listAnnouncements,
  listOnlineUsers,
  publishAnnouncement,
  updateAnnouncement,
} from '@/generated/endpoints/realtime/realtime';
import type { AnnouncementInput, ListAnnouncementsParams, ListOnlineUsersParams } from '@/generated/model';
import { pageSchema } from '@/shared/api/contracts';
import { tenantFromBase } from '@/shared/api/operation';
import { z } from 'zod';

export type { AnnouncementInput, ListAnnouncementsParams, ListOnlineUsersParams };

export const announcementItemSchema = z.object({
  id: z.string(),
  title: z.string(),
  author: z.string(),
  at: z.number(),
  body: z.string(),
});
export const announcementPageSchema = pageSchema(announcementItemSchema).extend({
  canWrite: z.boolean(),
  canPublish: z.boolean(),
});

export const onlineUserItemSchema = z.object({
  id: z.string(),
  email: z.string(),
  connectedAt: z.number(),
  lastSeenAt: z.number(),
  current: z.boolean(),
});
export const onlinePageSchema = pageSchema(onlineUserItemSchema);

export type Announcement = z.infer<typeof announcementItemSchema>;
export type AnnouncementPage = z.infer<typeof announcementPageSchema>;
export type OnlineUserItem = z.infer<typeof onlineUserItemSchema>;
export type OnlinePage = z.infer<typeof onlinePageSchema>;

/**
 * 读取租户仪表盘统计数据。
 */
export function fetchDashboardStats(base: string, signal?: AbortSignal) {
  return getDashboard(tenantFromBase(base), { signal });
}

/**
 * 分页读取租户公告及写权限标识并按契约校验。
 */
export async function fetchAnnouncements(
  base: string,
  params: ListAnnouncementsParams,
  signal?: AbortSignal,
) {
  return announcementPageSchema.parse(await listAnnouncements(tenantFromBase(base), params, { signal }));
}

/**
 * 发布新公告或更新已有公告。
 */
export function saveAnnouncement(base: string, id: string | undefined, input: AnnouncementInput) {
  const tenant = tenantFromBase(base);
  return id ? updateAnnouncement(tenant, id, input) : publishAnnouncement(tenant, input);
}

/**
 * 删除指定公告。
 */
export function removeAnnouncement(base: string, id: string) {
  return deleteAnnouncement(tenantFromBase(base), id);
}

/**
 * 分页读取当前租户在线连接会话并按契约校验。
 */
export async function fetchOnlineUsers(base: string, params: ListOnlineUsersParams, signal?: AbortSignal) {
  return onlinePageSchema.parse(await listOnlineUsers(tenantFromBase(base), params, { signal }));
}

/**
 * 验证近期 MFA 验证码后强制断开指定在线会话。
 */
export async function verifyAndDisconnectOnlineUser(base: string, id: string, code?: string) {
  if (code !== undefined) await verifyMfa({ code });
  await forceOffline(tenantFromBase(base), id);
}
