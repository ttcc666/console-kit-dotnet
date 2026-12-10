/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePermissionInspectionDataScopes } from './responsePermissionInspectionDataScopes';
import type { ResponsePermissionInspectionModulesItem } from './responsePermissionInspectionModulesItem';
import type { ResponsePermissionInspectionRolesItem } from './responsePermissionInspectionRolesItem';
import type { ResponsePermissionInspectionUser } from './responsePermissionInspectionUser';

export interface ResponsePermissionInspection {
  dataScopes: ResponsePermissionInspectionDataScopes;
  modules: ResponsePermissionInspectionModulesItem[];
  nodeIds: string[];
  operationIds: string[];
  roles: ResponsePermissionInspectionRolesItem[];
  tenant: string;
  user: ResponsePermissionInspectionUser;
}
