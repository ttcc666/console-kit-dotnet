/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedRecipientReadItemItemsItem } from './responsePagedRecipientReadItemItemsItem';

export interface ResponsePagedRecipientReadItem {
  hasNext: boolean;
  items: ResponsePagedRecipientReadItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
