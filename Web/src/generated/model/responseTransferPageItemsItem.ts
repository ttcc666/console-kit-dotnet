/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseTransferPageItemsItemErrorsItem } from './responseTransferPageItemsItemErrorsItem';

export type ResponseTransferPageItemsItem = {
  at: number;
  create: number;
  errorCount: number;
  errors: ResponseTransferPageItemsItemErrorsItem[];
  expiresAt: number;
  filename: string;
  id: string;
  provider: string;
  rows: number;
  status: string;
  update: number;
  /** @nullable */
  updatedAt: number | null;
};
