/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { SaveMenuNodeBodyLabels } from './saveMenuNodeBodyLabels';
import type { SaveMenuNodeBodyNewActionsItem } from './saveMenuNodeBodyNewActionsItem';

export type SaveMenuNodeBody = {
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
  labels?: SaveMenuNodeBodyLabels;
  /** @nullable */
  newActions?: SaveMenuNodeBodyNewActionsItem[] | null;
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
