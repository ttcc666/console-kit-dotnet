/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseDirectoryPageItemsItem } from './responseDirectoryPageItemsItem';

export interface ResponseDirectoryPage {
  hasNext: boolean;
  items: ResponseDirectoryPageItemsItem[];
  page: number;
  pageSize: number;
  scope: string;
  total: number;
  totalPages: number;
}
