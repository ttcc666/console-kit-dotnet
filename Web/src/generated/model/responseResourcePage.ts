/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseResourcePageFacets } from './responseResourcePageFacets';
import type { ResponseResourcePageItemsItem } from './responseResourcePageItemsItem';
import type { ResponseResourcePageOptions } from './responseResourcePageOptions';

export interface ResponseResourcePage {
  facets?: ResponseResourcePageFacets;
  hasNext: boolean;
  items: ResponseResourcePageItemsItem[];
  options?: ResponseResourcePageOptions;
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
