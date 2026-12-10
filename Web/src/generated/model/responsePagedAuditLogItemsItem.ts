/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedAuditLogItemsItemChangesItem } from './responsePagedAuditLogItemsItemChangesItem';

export type ResponsePagedAuditLogItemsItem = {
  actor: string;
  /** @nullable */
  after: string | null;
  at: number;
  /** @nullable */
  before: string | null;
  changes: ResponsePagedAuditLogItemsItemChangesItem[];
  id: string;
  module: string;
  name: string;
  outcome: string;
  /** @nullable */
  target: string | null;
};
