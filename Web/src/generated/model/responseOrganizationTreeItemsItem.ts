/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseOrganizationTreeItemsItemChildrenItem } from './responseOrganizationTreeItemsItemChildrenItem';

export type ResponseOrganizationTreeItemsItem = {
  children: ResponseOrganizationTreeItemsItemChildrenItem[];
  editVersion?: number;
  id: string;
  name: string;
  /** @nullable */
  parentId: string | null;
};
