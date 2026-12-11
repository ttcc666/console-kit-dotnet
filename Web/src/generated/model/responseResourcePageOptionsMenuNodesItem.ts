/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseResourcePageOptionsMenuNodesItemLabels } from './responseResourcePageOptionsMenuNodesItemLabels';
import type { ResponseResourcePageOptionsMenuNodesItemMenuLabels } from './responseResourcePageOptionsMenuNodesItemMenuLabels';

export type ResponseResourcePageOptionsMenuNodesItem = {
  component: string;
  enabled: boolean;
  id: string;
  kind: string;
  /** @nullable */
  labelKey?: string | null;
  /** @nullable */
  labels?: ResponseResourcePageOptionsMenuNodesItemLabels;
  /** @nullable */
  menuLabelKey?: string | null;
  /** @nullable */
  menuLabels?: ResponseResourcePageOptionsMenuNodesItemMenuLabels;
  /** @nullable */
  menuName?: string | null;
  /** @nullable */
  menuRequirement: string | null;
  name: string;
  operations: string[];
  /** @nullable */
  parentId: string | null;
};
