/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedSessionItemItemsItem } from './responsePagedSessionItemItemsItem';

export interface ResponsePagedSessionItem {
  hasNext: boolean;
  items: ResponsePagedSessionItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
