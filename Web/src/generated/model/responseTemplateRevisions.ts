/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseTemplateRevisionsItemsItem } from './responseTemplateRevisionsItemsItem';

export interface ResponseTemplateRevisions {
  canWrite: boolean;
  currentVersion: number;
  hasNext: boolean;
  items: ResponseTemplateRevisionsItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
