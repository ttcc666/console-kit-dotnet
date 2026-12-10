/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponsePermissionInventoryEndpointsItem } from './responsePermissionInventoryEndpointsItem';
import type { ResponsePermissionInventoryPermissionsItem } from './responsePermissionInventoryPermissionsItem';

export interface ResponsePermissionInventory {
  endpoints: ResponsePermissionInventoryEndpointsItem[];
  permissions: ResponsePermissionInventoryPermissionsItem[];
  unclassifiedCount: number;
  warning: string;
}
