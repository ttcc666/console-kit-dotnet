/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedFailureEventItemsItem } from './responsePagedFailureEventItemsItem';

export interface ResponsePagedFailureEvent {
  hasNext: boolean;
  items: ResponsePagedFailureEventItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
