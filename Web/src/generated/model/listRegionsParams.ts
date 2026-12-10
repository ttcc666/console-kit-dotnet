/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */

export type ListRegionsParams = {
  parentCode?: string;
  level?: number;
  hotOnly?: boolean;
  enabledOnly?: boolean;
  page?: number;
  pageSize?: number;
  /**
   * @minLength 0
   * @maxLength 120
   */
  q?: string;
  from?: number;
  to?: number;
};
