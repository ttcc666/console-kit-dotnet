/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */

export interface ResponseTenantLifecycleResult {
  /** @nullable */
  archivedAt: number | null;
  /** @nullable */
  expiresAt: number | null;
  /** @nullable */
  id: string | null;
  /** @nullable */
  inviteExpiresAt: number | null;
  /** @nullable */
  maxMembers: number | null;
  memberCount: number;
  name: string;
  plan: string;
  state: string;
  tenant: string;
}
