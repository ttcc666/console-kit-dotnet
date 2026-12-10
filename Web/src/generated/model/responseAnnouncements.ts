/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseAnnouncementsItemsItem } from './responseAnnouncementsItemsItem';

export interface ResponseAnnouncements {
  canPublish: boolean;
  canWrite: boolean;
  hasNext: boolean;
  items: ResponseAnnouncementsItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
