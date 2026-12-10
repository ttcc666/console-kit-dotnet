/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedCacheEntryInfoItemsItem } from './responsePagedCacheEntryInfoItemsItem';

export interface ResponsePagedCacheEntryInfo {
  hasNext: boolean;
  items: ResponsePagedCacheEntryInfoItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
