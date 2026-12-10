/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedTenantPackageItemItemsItem } from './responsePagedTenantPackageItemItemsItem';

export interface ResponsePagedTenantPackageItem {
  hasNext: boolean;
  items: ResponsePagedTenantPackageItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
