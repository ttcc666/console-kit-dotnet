/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { MenuActionInput } from './menuActionInput';
import type { MenuNodeInputLabels } from './menuNodeInputLabels';

export interface MenuNodeInput {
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
  labels?: MenuNodeInputLabels;
  /** @nullable */
  newActions?: MenuActionInput[] | null;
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
}
