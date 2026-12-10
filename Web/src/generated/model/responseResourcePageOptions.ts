/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseResourcePageOptionsDepartmentsItem } from './responseResourcePageOptionsDepartmentsItem';
import type { ResponseResourcePageOptionsMenuNodesItem } from './responseResourcePageOptionsMenuNodesItem';
import type { ResponseResourcePageOptionsPositionsItem } from './responseResourcePageOptionsPositionsItem';
import type { ResponseResourcePageOptionsRecipientsItem } from './responseResourcePageOptionsRecipientsItem';
import type { ResponseResourcePageOptionsRolesItem } from './responseResourcePageOptionsRolesItem';

export type ResponseResourcePageOptions = {
  /** @nullable */
  departments?: ResponseResourcePageOptionsDepartmentsItem[] | null;
  /** @nullable */
  menuNodes?: ResponseResourcePageOptionsMenuNodesItem[] | null;
  /** @nullable */
  misfirePolicies?: string[] | null;
  /** @nullable */
  positions?: ResponseResourcePageOptionsPositionsItem[] | null;
  /** @nullable */
  recipients?: ResponseResourcePageOptionsRecipientsItem[] | null;
  /** @nullable */
  roles?: ResponseResourcePageOptionsRolesItem[] | null;
  /** @nullable */
  scheduleModes?: string[] | null;
  /** @nullable */
  taskTypes?: string[] | null;
  /** @nullable */
  timeZones?: string[] | null;
};
