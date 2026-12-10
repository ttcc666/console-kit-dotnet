/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedRegionItemItemsItem } from './responsePagedRegionItemItemsItem';

export interface ResponsePagedRegionItem {
  hasNext: boolean;
  items: ResponsePagedRegionItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
