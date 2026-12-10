/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseDeliveryDetailItem } from './responseDeliveryDetailItem';

export interface ResponseDeliveryDetail {
  body: string;
  /** @nullable */
  categoryId?: string | null;
  /** @nullable */
  categoryName?: string | null;
  item: ResponseDeliveryDetailItem;
  readCount: number;
}
