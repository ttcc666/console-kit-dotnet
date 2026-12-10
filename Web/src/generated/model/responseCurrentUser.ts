/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseCurrentUserTenantsItem } from './responseCurrentUserTenantsItem';

export interface ResponseCurrentUser {
  /** @nullable */
  email: string | null;
  /** @nullable */
  impersonatedBy?: string | null;
  tenants: ResponseCurrentUserTenantsItem[];
}
