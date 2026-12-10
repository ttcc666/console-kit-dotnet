/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedDictionaryEntryItemItemsItem } from './responsePagedDictionaryEntryItemItemsItem';

export interface ResponsePagedDictionaryEntryItem {
  hasNext: boolean;
  items: ResponsePagedDictionaryEntryItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
