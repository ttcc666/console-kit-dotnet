/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type {
  AnnouncementInput,
  ListAnnouncementsParams,
  ListOnlineUsersParams,
  ListPlatformAccessLogParams,
  ListTenantAccessLogParams,
  ResponseAccessPage,
  ResponseAnnouncements,
  ResponseDashboard,
  ResponseIdResult,
  ResponseOnlinePage
} from '../../model';

import { orvalRequest } from '../../../shared/api/orval';
import type { BodyType } from '../../../shared/api/orval';


type SecondParameter<T extends (...args: never) => unknown> = Parameters<T>[1];


  export const listPlatformAccessLog = (
    params?: ListPlatformAccessLogParams,
 options?: SecondParameter<typeof orvalRequest<ResponseAccessPage>>,) => {
      return orvalRequest<ResponseAccessPage>(
      {url: `/api/platform/access-logs`, method: 'GET',
        params
    },
      options);
    }
  export const listTenantAccessLog = (
    tenant: string,
    params?: ListTenantAccessLogParams,
 options?: SecondParameter<typeof orvalRequest<ResponseAccessPage>>,) => {
      return orvalRequest<ResponseAccessPage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/access-logs`, method: 'GET',
        params
    },
      options);
    }
  export const listAnnouncements = (
    tenant: string,
    params?: ListAnnouncementsParams,
 options?: SecondParameter<typeof orvalRequest<ResponseAnnouncements>>,) => {
      return orvalRequest<ResponseAnnouncements>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/announcements`, method: 'GET',
        params
    },
      options);
    }
  export const publishAnnouncement = (
    tenant: string,
    announcementInput: BodyType<AnnouncementInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdResult>>,) => {
      return orvalRequest<ResponseIdResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/announcements`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: announcementInput
    },
      options);
    }
  export const deleteAnnouncement = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/announcements/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const updateAnnouncement = (
    tenant: string,
    id: string,
    announcementInput: BodyType<AnnouncementInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/announcements/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: announcementInput
    },
      options);
    }
  export const getDashboard = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseDashboard>>,) => {
      return orvalRequest<ResponseDashboard>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dashboard`, method: 'GET'
    },
      options);
    }
  export const listOnlineUsers = (
    tenant: string,
    params?: ListOnlineUsersParams,
 options?: SecondParameter<typeof orvalRequest<ResponseOnlinePage>>,) => {
      return orvalRequest<ResponseOnlinePage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/online`, method: 'GET',
        params
    },
      options);
    }
  export const forceOffline = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/online/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export type ListPlatformAccessLogResult = NonNullable<Awaited<ReturnType<typeof listPlatformAccessLog>>>
export type ListTenantAccessLogResult = NonNullable<Awaited<ReturnType<typeof listTenantAccessLog>>>
export type ListAnnouncementsResult = NonNullable<Awaited<ReturnType<typeof listAnnouncements>>>
export type PublishAnnouncementResult = NonNullable<Awaited<ReturnType<typeof publishAnnouncement>>>
export type DeleteAnnouncementResult = NonNullable<Awaited<ReturnType<typeof deleteAnnouncement>>>
export type UpdateAnnouncementResult = NonNullable<Awaited<ReturnType<typeof updateAnnouncement>>>
export type GetDashboardResult = NonNullable<Awaited<ReturnType<typeof getDashboard>>>
export type ListOnlineUsersResult = NonNullable<Awaited<ReturnType<typeof listOnlineUsers>>>
export type ForceOfflineResult = NonNullable<Awaited<ReturnType<typeof forceOffline>>>
