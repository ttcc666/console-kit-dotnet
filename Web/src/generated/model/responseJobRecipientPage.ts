/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseJobRecipientPageItemsItem } from './responseJobRecipientPageItemsItem';
import type { ResponseJobRecipientPageSelected } from './responseJobRecipientPageSelected';

export interface ResponseJobRecipientPage {
  hasNext: boolean;
  items: ResponseJobRecipientPageItemsItem[];
  page: number;
  pageSize: number;
  selected: ResponseJobRecipientPageSelected;
  total: number;
  totalPages: number;
}
