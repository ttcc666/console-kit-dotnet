/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseMenuTreeItemsItemLabels } from './responseMenuTreeItemsItemLabels';

export type ResponseMenuTreeItemsItem = {
  /** @nullable */
  actionKey?: string | null;
  /** @nullable */
  componentKey?: string | null;
  enabled?: boolean;
  /** @nullable */
  icon?: string | null;
  id: string;
  kind: string;
  label: string;
  /** @nullable */
  labelKey?: string | null;
  /** @nullable */
  labels?: ResponseMenuTreeItemsItemLabels;
  order: number;
  /** @nullable */
  parentId: string | null;
  /** @nullable */
  permission: string | null;
  /** @nullable */
  roleIds?: string[] | null;
  /** @nullable */
  routeKey: string | null;
  /** @nullable */
  routePath?: string | null;
  version?: number;
  visible: boolean;
};
