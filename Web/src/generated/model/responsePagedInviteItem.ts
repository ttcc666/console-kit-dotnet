/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedInviteItemItemsItem } from './responsePagedInviteItemItemsItem';

export interface ResponsePagedInviteItem {
  hasNext: boolean;
  items: ResponsePagedInviteItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
