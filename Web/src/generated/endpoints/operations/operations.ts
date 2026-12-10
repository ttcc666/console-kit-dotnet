/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type {
  ClearCacheInput,
  CreateJobsBody,
  ExportAuditParams,
  JobRecipientsParams,
  ListAuditEventsParams,
  ListCacheKeysParams,
  ListInboxParams,
  ListJobRunsParams,
  ListJobsParams,
  ListPlatformFailuresParams,
  ListTenantFailuresParams,
  ResponseCountResult,
  ResponseJobRecipientPage,
  ResponseMonitorResult,
  ResponsePagedAuditLog,
  ResponsePagedCacheEntryInfo,
  ResponsePagedFailureEvent,
  ResponsePagedJobRun,
  ResponseQueuedRun,
  ResponseResourcePage,
  ResponseResourceSaved,
  ResponseStatusResult,
  UpdateJobsBody
} from '../../model';

import { orvalRequest } from '../../../shared/api/orval';
import type { BodyType } from '../../../shared/api/orval';


type SecondParameter<T extends (...args: never) => unknown> = Parameters<T>[1];


  export const getMonitor = (

 options?: SecondParameter<typeof orvalRequest<ResponseMonitorResult>>,) => {
      return orvalRequest<ResponseMonitorResult>(
      {url: `/api/operations/monitor`, method: 'GET'
    },
      options);
    }
  export const listPlatformFailures = (
    params?: ListPlatformFailuresParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedFailureEvent>>,) => {
      return orvalRequest<ResponsePagedFailureEvent>(
      {url: `/api/platform/audit/failures`, method: 'GET',
        params
    },
      options);
    }
  export const listCacheKeys = (
    params?: ListCacheKeysParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedCacheEntryInfo>>,) => {
      return orvalRequest<ResponsePagedCacheEntryInfo>(
      {url: `/api/platform/cache`, method: 'GET',
        params
    },
      options);
    }
  export const clearCacheByPrefix = (
    nullClearCacheInput?: BodyType<null | ClearCacheInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseCountResult>>,) => {
      return orvalRequest<ResponseCountResult>(
      {url: `/api/platform/cache/clear`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: nullClearCacheInput
    },
      options);
    }
  export const clearCacheKey = (
    key: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/cache/${encodeURIComponent(String(key))}`, method: 'DELETE'
    },
      options);
    }
  export const listAuditEvents = (
    tenant: string,
    params?: ListAuditEventsParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedAuditLog>>,) => {
      return orvalRequest<ResponsePagedAuditLog>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/audit/events`, method: 'GET',
        params
    },
      options);
    }
  export const exportAudit = (
    tenant: string,
    params?: ExportAuditParams,
 options?: SecondParameter<typeof orvalRequest<Blob>>,) => {
      return orvalRequest<Blob>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/audit/export.csv`, method: 'GET',
        params,
        responseType: 'blob'
    },
      options);
    }
  export const listTenantFailures = (
    tenant: string,
    params?: ListTenantFailuresParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedFailureEvent>>,) => {
      return orvalRequest<ResponsePagedFailureEvent>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/audit/failures`, method: 'GET',
        params
    },
      options);
    }
  export const listInbox = (
    tenant: string,
    params?: ListInboxParams,
 options?: SecondParameter<typeof orvalRequest<ResponseResourcePage>>,) => {
      return orvalRequest<ResponseResourcePage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/inbox`, method: 'GET',
        params
    },
      options);
    }
  export const markAllInboxRead = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseCountResult>>,) => {
      return orvalRequest<ResponseCountResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/inbox/read-all`, method: 'POST'
    },
      options);
    }
  export const deleteInbox = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/inbox/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const markInboxRead = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/inbox/${encodeURIComponent(String(id))}/read`, method: 'POST'
    },
      options);
    }
  export const listJobs = (
    tenant: string,
    params?: ListJobsParams,
 options?: SecondParameter<typeof orvalRequest<ResponseResourcePage>>,) => {
      return orvalRequest<ResponseResourcePage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/jobs`, method: 'GET',
        params
    },
      options);
    }
  export const createJobs = (
    tenant: string,
    createJobsBody: BodyType<CreateJobsBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/jobs`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: createJobsBody
    },
      options);
    }
  export const jobRecipients = (
    tenant: string,
    params?: JobRecipientsParams,
 options?: SecondParameter<typeof orvalRequest<ResponseJobRecipientPage>>,) => {
      return orvalRequest<ResponseJobRecipientPage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/jobs/recipients`, method: 'GET',
        params
    },
      options);
    }
  export const deleteJob = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/jobs/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const updateJobs = (
    tenant: string,
    id: string,
    updateJobsBody: BodyType<UpdateJobsBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/jobs/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: updateJobsBody
    },
      options);
    }
  export const runJob = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<ResponseQueuedRun>>,) => {
      return orvalRequest<ResponseQueuedRun>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/jobs/${encodeURIComponent(String(id))}/run`, method: 'POST'
    },
      options);
    }
  export const listJobRuns = (
    tenant: string,
    id: string,
    params?: ListJobRunsParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedJobRun>>,) => {
      return orvalRequest<ResponsePagedJobRun>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/jobs/${encodeURIComponent(String(id))}/runs`, method: 'GET',
        params
    },
      options);
    }
  export const retryJob = (
    tenant: string,
    id: string,
    runId: string,
 options?: SecondParameter<typeof orvalRequest<ResponseQueuedRun>>,) => {
      return orvalRequest<ResponseQueuedRun>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/jobs/${encodeURIComponent(String(id))}/runs/${encodeURIComponent(String(runId))}/retry`, method: 'POST'
    },
      options);
    }
  export const health = (

 options?: SecondParameter<typeof orvalRequest<ResponseStatusResult>>,) => {
      return orvalRequest<ResponseStatusResult>(
      {url: `/healthz`, method: 'GET'
    },
      options);
    }
  export type GetMonitorResult = NonNullable<Awaited<ReturnType<typeof getMonitor>>>
export type ListPlatformFailuresResult = NonNullable<Awaited<ReturnType<typeof listPlatformFailures>>>
export type ListCacheKeysResult = NonNullable<Awaited<ReturnType<typeof listCacheKeys>>>
export type ClearCacheByPrefixResult = NonNullable<Awaited<ReturnType<typeof clearCacheByPrefix>>>
export type ClearCacheKeyResult = NonNullable<Awaited<ReturnType<typeof clearCacheKey>>>
export type ListAuditEventsResult = NonNullable<Awaited<ReturnType<typeof listAuditEvents>>>
export type ExportAuditResult = NonNullable<Awaited<ReturnType<typeof exportAudit>>>
export type ListTenantFailuresResult = NonNullable<Awaited<ReturnType<typeof listTenantFailures>>>
export type ListInboxResult = NonNullable<Awaited<ReturnType<typeof listInbox>>>
export type MarkAllInboxReadResult = NonNullable<Awaited<ReturnType<typeof markAllInboxRead>>>
export type DeleteInboxResult = NonNullable<Awaited<ReturnType<typeof deleteInbox>>>
export type MarkInboxReadResult = NonNullable<Awaited<ReturnType<typeof markInboxRead>>>
export type ListJobsResult = NonNullable<Awaited<ReturnType<typeof listJobs>>>
export type CreateJobsResult = NonNullable<Awaited<ReturnType<typeof createJobs>>>
export type JobRecipientsResult = NonNullable<Awaited<ReturnType<typeof jobRecipients>>>
export type DeleteJobResult = NonNullable<Awaited<ReturnType<typeof deleteJob>>>
export type UpdateJobsResult = NonNullable<Awaited<ReturnType<typeof updateJobs>>>
export type RunJobResult = NonNullable<Awaited<ReturnType<typeof runJob>>>
export type ListJobRunsResult = NonNullable<Awaited<ReturnType<typeof listJobRuns>>>
export type RetryJobResult = NonNullable<Awaited<ReturnType<typeof retryJob>>>
export type HealthResult = NonNullable<Awaited<ReturnType<typeof health>>>
