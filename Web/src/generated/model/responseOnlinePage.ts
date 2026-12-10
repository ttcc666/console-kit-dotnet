/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseOnlinePageItemsItem } from './responseOnlinePageItemsItem';

export interface ResponseOnlinePage {
  hasNext: boolean;
  items: ResponseOnlinePageItemsItem[];
  page: number;
  pageSize: number;
  scope: string;
  total: number;
  totalPages: number;
}
