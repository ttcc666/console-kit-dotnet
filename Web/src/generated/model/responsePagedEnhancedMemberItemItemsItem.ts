/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePagedEnhancedMemberItemItemsItemRolesItem } from './responsePagedEnhancedMemberItemItemsItemRolesItem';

export type ResponsePagedEnhancedMemberItemItemsItem = {
  active: boolean;
  /** @nullable */
  deletedAt: number | null;
  /** @nullable */
  department: string | null;
  departmentIds: string[];
  /** @nullable */
  departmentName: string | null;
  departmentNames: string[];
  email: string;
  id: string;
  isManager: boolean;
  online: boolean;
  owner: boolean;
  roles: ResponsePagedEnhancedMemberItemItemsItemRolesItem[];
};
