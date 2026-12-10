/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseConfigHistoryPageItemsItem } from './responseConfigHistoryPageItemsItem';

export interface ResponseConfigHistoryPage {
  currentVersion: number;
  hasNext: boolean;
  items: ResponseConfigHistoryPageItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
