/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseResourcePageItemsItemChangesItem } from './responseResourcePageItemsItemChangesItem';
import type { ResponseResourcePageItemsItemData } from './responseResourcePageItemsItemData';
import type { ResponseResourcePageItemsItemPositionsItem } from './responseResourcePageItemsItemPositionsItem';
import type { ResponseResourcePageItemsItemRolesItem } from './responseResourcePageItemsItemRolesItem';

export type ResponseResourcePageItemsItem = {
  /** @nullable */
  active?: boolean | null;
  /** @nullable */
  actor?: string | null;
  /** @nullable */
  after?: string | null;
  /** @nullable */
  at?: number | null;
  /** @nullable */
  before?: string | null;
  /** @nullable */
  body?: string | null;
  /** @nullable */
  changes?: ResponseResourcePageItemsItemChangesItem[] | null;
  /** @nullable */
  cron?: string | null;
  /** @nullable */
  data?: ResponseResourcePageItemsItemData;
  /** @nullable */
  dataDepartmentIds?: string[] | null;
  /** @nullable */
  dataScope?: string | null;
  /** @nullable */
  department?: string | null;
  /** @nullable */
  departmentName?: string | null;
  /** @nullable */
  due?: number | null;
  /** @nullable */
  editVersion?: number | null;
  /** @nullable */
  enabled?: number | null;
  /** @nullable */
  grants?: string[] | null;
  id: string;
  /** @nullable */
  last_error?: string | null;
  /** @nullable */
  last_finished?: number | null;
  /** @nullable */
  last_run?: string | null;
  /** @nullable */
  last_started?: number | null;
  /** @nullable */
  last_status?: string | null;
  /** @nullable */
  minutes?: number | null;
  /** @nullable */
  misfire_policy?: string | null;
  /** @nullable */
  module?: string | null;
  name: string;
  /** @nullable */
  nodeIds?: string[] | null;
  /** @nullable */
  outcome?: string | null;
  /** @nullable */
  owner?: boolean | null;
  /** @nullable */
  positions?: ResponseResourcePageItemsItemPositionsItem[] | null;
  /** @nullable */
  recipient?: string | null;
  /** @nullable */
  roles?: ResponseResourcePageItemsItemRolesItem[] | null;
  /** @nullable */
  schedule_mode?: string | null;
  /** @nullable */
  seen?: number | null;
  /** @nullable */
  target?: string | null;
  /** @nullable */
  task_type?: string | null;
  /** @nullable */
  time_zone?: string | null;
};
