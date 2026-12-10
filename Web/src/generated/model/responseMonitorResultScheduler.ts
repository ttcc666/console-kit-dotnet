/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */

export type ResponseMonitorResultScheduler = {
  coordination: string;
  enabled: boolean;
  engine: string;
  /** @nullable */
  lastCompletedAt: string | null;
  /** @nullable */
  lastCompletedSuccessfully: boolean | null;
  /** @nullable */
  lastStartedAt: string | null;
  pollSeconds: number;
};
