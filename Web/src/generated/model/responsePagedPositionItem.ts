/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedPositionItemItemsItem } from './responsePagedPositionItemItemsItem';

export interface ResponsePagedPositionItem {
  hasNext: boolean;
  items: ResponsePagedPositionItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
