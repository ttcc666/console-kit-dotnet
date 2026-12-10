/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedJobRunItemsItem } from './responsePagedJobRunItemsItem';

export interface ResponsePagedJobRun {
  hasNext: boolean;
  items: ResponsePagedJobRunItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
