/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { SaveTenantMenuTemplateNodeBodyNewActionsItem } from './saveTenantMenuTemplateNodeBodyNewActionsItem';

export type SaveTenantMenuTemplateNodeBody = {
  /** @nullable */
  actionKey?: string | null;
  /** @nullable */
  componentKey?: string | null;
  /** @nullable */
  enabled?: boolean | null;
  /** @nullable */
  expectedVersion?: number | null;
  /** @nullable */
  icon?: string | null;
  kind: string;
  label: string;
  /** @nullable */
  newActions?: SaveTenantMenuTemplateNodeBodyNewActionsItem[] | null;
  /** @nullable */
  order?: number | null;
  /** @nullable */
  parentId?: string | null;
  /** @nullable */
  permission?: string | null;
  /** @nullable */
  roleIds?: string[] | null;
  /** @nullable */
  routeKey?: string | null;
  /** @nullable */
  routePath?: string | null;
  /** @nullable */
  visible?: boolean | null;
};
