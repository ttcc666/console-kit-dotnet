/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseMessageCategoryTreeItemsItemChildrenItem } from './responseMessageCategoryTreeItemsItemChildrenItem';

export type ResponseMessageCategoryTreeItemsItem = {
  children: ResponseMessageCategoryTreeItemsItemChildrenItem[];
  code: string;
  enabled: boolean;
  id: string;
  name: string;
  /** @nullable */
  parentId: string | null;
  sortOrder: number;
};
