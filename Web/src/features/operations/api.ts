// 定义运维模块（缓存、监控、审计、定时任务、收件箱及日志）的请求响应契约。
import type { Translator } from '@/shared/workspace-context';
import {
  clearCacheByPrefix,
  clearCacheKey,
  deleteInbox,
  deleteJob,
  exportAudit,
  getMonitor,
  jobRecipients,
  listAuditEvents,
  listCacheKeys,
  listJobRuns,
  listTenantFailures,
  markAllInboxRead,
  markInboxRead,
  retryJob,
  runJob,
} from '@/generated/endpoints/operations/operations';
import { listPlatformAccessLog, listTenantAccessLog } from '@/generated/endpoints/realtime/realtime';
import type {
  ExportAuditParams,
  JobRecipientsParams,
  ListAuditEventsParams,
  ListCacheKeysParams,
  ListJobRunsParams,
  ListPlatformAccessLogParams,
  ListTenantAccessLogParams,
  ListTenantFailuresParams,
} from '@/generated/model';
import { saveBlob } from '@/shared/api/client';
import { pageSchema } from '@/shared/api/contracts';
import { tenantFromBase } from '@/shared/api/operation';
import { z } from 'zod';

export type {
  ExportAuditParams,
  JobRecipientsParams,
  ListAuditEventsParams,
  ListCacheKeysParams,
  ListJobRunsParams,
  ListTenantFailuresParams,
};

export const cacheEntrySchema = z.object({
  key: z.string(),
  category: z.string(),
  createdAt: z.number(),
  expiresAt: z.number().nullable(),
});
export const cachePageSchema = pageSchema(cacheEntrySchema);
export const countResultSchema = z.object({ updated: z.number().int() });

export const auditChangeSchema = z.object({
  field: z.string(),
  before: z.unknown(),
  after: z.unknown(),
});
export const auditLogSchema = z.object({
  id: z.string(),
  name: z.string(),
  action: z.string().optional(),
  actor: z.string(),
  outcome: z.string(),
  at: z.number(),
  target: z.string().nullable(),
  module: z.string(),
  before: z.string().nullable(),
  after: z.string().nullable(),
  changes: z.array(auditChangeSchema),
  ip: z.string().nullable().optional(),
  ipLocation: z.string().nullable().optional(),
});
export const auditPageSchema = pageSchema(auditLogSchema);

export const jobRunSchema = z.object({
  id: z.string(),
  status: z.string(),
  trigger: z.string(),
  created: z.number(),
  started: z.number().nullable(),
  finished: z.number().nullable(),
  error: z.string().nullable(),
  actor: z.string(),
  retry_of: z.string().nullable(),
});
export const jobRunPageSchema = pageSchema(jobRunSchema);

export const jobRecipientSchema = z.object({ id: z.string(), name: z.string() });
export const jobRecipientPageSchema = pageSchema(jobRecipientSchema).extend({
  selected: jobRecipientSchema.extend({ active: z.boolean() }).nullable(),
});

export const accessLogItemSchema = z.object({
  id: z.string().nullable().optional(),
  event: z.string().optional(),
  at: z.number().optional(),
  actor: z.string().optional(),
  ip: z.string().nullable().optional(),
  ipLocation: z.string().nullable().optional(),
});
export const accessLogPageSchema = pageSchema(accessLogItemSchema).extend({
  scope: z.string(),
});

export const failureEventSchema = z.object({
  id: z.string(),
  at: z.number(),
  level: z.string(),
  category: z.string(),
  event: z.string(),
  traceId: z.string(),
  path: z.string(),
  status: z.number().int(),
});
export const failureEventPageSchema = pageSchema(failureEventSchema);

export type CacheEntry = z.infer<typeof cacheEntrySchema>;
export type CachePage = z.infer<typeof cachePageSchema>;
export type AuditChange = z.infer<typeof auditChangeSchema>;
export type AuditLogItem = z.infer<typeof auditLogSchema>;
export type JobRunItem = z.infer<typeof jobRunSchema>;
export type JobRecipientPage = z.infer<typeof jobRecipientPageSchema>;
export type AccessLogItem = z.infer<typeof accessLogItemSchema>;
export type FailureEventItem = z.infer<typeof failureEventSchema>;

export async function fetchCacheKeys(params: ListCacheKeysParams, signal?: AbortSignal) {
  return cachePageSchema.parse(await listCacheKeys(params, { signal }));
}

export function removeCacheKey(key: string) {
  return clearCacheKey(key);
}

export async function clearCachePrefix(prefix: string) {
  return countResultSchema.parse(await clearCacheByPrefix({ prefix }));
}

export function fetchServerMonitor(signal?: AbortSignal) {
  return getMonitor({ signal });
}

export async function fetchAuditEvents(base: string, params: ListAuditEventsParams, signal?: AbortSignal) {
  return auditPageSchema.parse(await listAuditEvents(tenantFromBase(base), params, { signal }));
}

export async function exportAuditCsv(base: string, params: ExportAuditParams) {
  saveBlob(await exportAudit(tenantFromBase(base), params), 'audit-events.csv');
}

export async function fetchJobRuns(
  base: string,
  id: string,
  params: ListJobRunsParams,
  signal?: AbortSignal,
) {
  return jobRunPageSchema.parse(await listJobRuns(tenantFromBase(base), id, params, { signal }));
}

export function triggerJobRun(base: string, id: string) {
  return runJob(tenantFromBase(base), id);
}

export function retryJobRun(base: string, id: string, runId: string) {
  return retryJob(tenantFromBase(base), id, runId);
}

export async function fetchJobRecipients(base: string, params: JobRecipientsParams, signal?: AbortSignal) {
  return jobRecipientPageSchema.parse(await jobRecipients(tenantFromBase(base), params, { signal }));
}

export async function fetchAccessLogs(
  base: string | undefined,
  params: ListTenantAccessLogParams & ListPlatformAccessLogParams,
  signal?: AbortSignal,
) {
  const data = base
    ? await listTenantAccessLog(tenantFromBase(base), params, { signal })
    : await listPlatformAccessLog(params, { signal });
  return accessLogPageSchema.parse(data);
}

export async function fetchTenantFailures(
  base: string,
  params: ListTenantFailuresParams,
  signal?: AbortSignal,
) {
  return failureEventPageSchema.parse(await listTenantFailures(tenantFromBase(base), params, { signal }));
}

export function removeTenantJob(base: string, id: string) {
  return deleteJob(tenantFromBase(base), id);
}

export function markAllTenantInboxRead(base: string) {
  return markAllInboxRead(tenantFromBase(base));
}

export function markTenantInboxItemRead(base: string, id: string) {
  return markInboxRead(tenantFromBase(base), id);
}

export function removeTenantInboxItem(base: string, id: string) {
  return deleteInbox(tenantFromBase(base), id);
}

const ipLocationKeys: Record<string, string> = {
  本机回环: 'operations.ip_location.loopback',
  '内网 IP': 'operations.ip_location.private_ipv4',
  运营商内网: 'operations.ip_location.cgnat',
  '内网 IPv6': 'operations.ip_location.private_ipv6',
};

export function formatIpLocation(value: string | null | undefined, t: Translator) {
  if (!value) return '—';
  const key = ipLocationKeys[value];
  return key ? t(key) : value;
}
