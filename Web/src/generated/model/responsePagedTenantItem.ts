/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedTenantItemItemsItem } from './responsePagedTenantItemItemsItem';

export interface ResponsePagedTenantItem {
  hasNext: boolean;
  items: ResponsePagedTenantItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
