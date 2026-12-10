/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedAuditLogItemsItem } from './responsePagedAuditLogItemsItem';

export interface ResponsePagedAuditLog {
  hasNext: boolean;
  items: ResponsePagedAuditLogItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
