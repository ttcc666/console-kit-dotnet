/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */

export type ListAuditEventsParams = {
  page?: number;
  pageSize?: number;
  /**
   * @minLength 0
   * @maxLength 120
   */
  q?: string;
  from?: number;
  to?: number;
  actor?: string;
  action?: string;
  module?: string;
  outcome?: string;
};
