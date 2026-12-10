/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseDashboardDaysItem } from './responseDashboardDaysItem';

export interface ResponseDashboard {
  announcements: number;
  days: ResponseDashboardDaysItem[];
  /** @nullable */
  members: number | null;
  /** @nullable */
  online: number | null;
  /** @nullable */
  roles: number | null;
  /** @nullable */
  title: string | null;
  unread: number;
}
