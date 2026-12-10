/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseTransferPageItemsItem } from './responseTransferPageItemsItem';
import type { ResponseTransferPageProvidersItem } from './responseTransferPageProvidersItem';

export interface ResponseTransferPage {
  hasNext: boolean;
  items: ResponseTransferPageItemsItem[];
  maxFileBytes: number;
  maxRows: number;
  page: number;
  pageSize: number;
  providers: ResponseTransferPageProvidersItem[];
  total: number;
  totalPages: number;
}
