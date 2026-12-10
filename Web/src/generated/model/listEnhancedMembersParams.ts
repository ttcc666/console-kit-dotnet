/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */

export type ListEnhancedMembersParams = {
  departmentId?: string;
  roleId?: string;
  active?: boolean;
  managerOnly?: boolean;
  recycled?: boolean;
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
