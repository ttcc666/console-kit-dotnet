/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseFileInventoryItemsItem } from './responseFileInventoryItemsItem';

export interface ResponseFileInventory {
  canUpload: boolean;
  defaultProvider: string;
  editable: boolean;
  hasNext: boolean;
  items: ResponseFileInventoryItemsItem[];
  maxFileBytes: number;
  page: number;
  pageSize: number;
  providers: string[];
  quotaBytes: number;
  total: number;
  totalPages: number;
  usageBytes: number;
  usageIsScoped: boolean;
}
