/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedDeliveryItemItemsItem } from './responsePagedDeliveryItemItemsItem';

export interface ResponsePagedDeliveryItem {
  hasNext: boolean;
  items: ResponsePagedDeliveryItemItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
