/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedPlatformUserItemsItem } from './responsePagedPlatformUserItemsItem';

export interface ResponsePagedPlatformUser {
  hasNext: boolean;
  items: ResponsePagedPlatformUserItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
