/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseTemplatePageItemsItem } from './responseTemplatePageItemsItem';

export interface ResponseTemplatePage {
  canWrite: boolean;
  hasNext: boolean;
  items: ResponseTemplatePageItemsItem[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}
