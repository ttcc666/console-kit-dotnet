/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedDictionaryTypeItemItemsItem } from './responsePagedDictionaryTypeItemItemsItem';

export interface ResponsePagedDictionaryTypeItem {
  hasNext: boolean;
  items: ResponsePagedDictionaryTypeItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
