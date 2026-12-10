/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseMenuTreeAccessibleItemsItem } from './responseMenuTreeAccessibleItemsItem';
import type { ResponseMenuTreeItemsItem } from './responseMenuTreeItemsItem';
import type { ResponseMenuTreeRolesItem } from './responseMenuTreeRolesItem';
import type { ResponseMenuTreeRoutesItem } from './responseMenuTreeRoutesItem';

export interface ResponseMenuTree {
  accessibleItems: ResponseMenuTreeAccessibleItemsItem[];
  items: ResponseMenuTreeItemsItem[];
  legacyOperationIds: string[];
  manifestVersion: string;
  operationIds: string[];
  permissions: string[];
  roles: ResponseMenuTreeRolesItem[];
  routes: ResponseMenuTreeRoutesItem[];
}
