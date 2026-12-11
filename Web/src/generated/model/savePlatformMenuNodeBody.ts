/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { SavePlatformMenuNodeBodyLabels } from './savePlatformMenuNodeBodyLabels';
import type { SavePlatformMenuNodeBodyNewActionsItem } from './savePlatformMenuNodeBodyNewActionsItem';

export type SavePlatformMenuNodeBody = {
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
  labels?: SavePlatformMenuNodeBodyLabels;
  /** @nullable */
  newActions?: SavePlatformMenuNodeBodyNewActionsItem[] | null;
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
