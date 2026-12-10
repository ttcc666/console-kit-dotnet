/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseTransferItemErrorsItem } from './responseTransferItemErrorsItem';

export interface ResponseTransferItem {
  at: number;
  create: number;
  errorCount: number;
  errors: ResponseTransferItemErrorsItem[];
  expiresAt: number;
  filename: string;
  id: string;
  provider: string;
  rows: number;
  status: string;
  update: number;
  /** @nullable */
  updatedAt: number | null;
}
