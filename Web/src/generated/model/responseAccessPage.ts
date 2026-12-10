/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseAccessPageItemsItem } from './responseAccessPageItemsItem';

export interface ResponseAccessPage {
  hasNext: boolean;
  items: ResponseAccessPageItemsItem[];
  page: number;
  pageSize: number;
  scope: string;
  total: number;
  totalPages: number;
}
