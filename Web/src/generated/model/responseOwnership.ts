/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseOwnershipItemsItem } from './responseOwnershipItemsItem';

export interface ResponseOwnership {
  current: string;
  hasNext: boolean;
  items: ResponseOwnershipItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
