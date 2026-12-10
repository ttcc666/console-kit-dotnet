/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseMonitorResultHost } from './responseMonitorResultHost';
import type { ResponseMonitorResultNetwork } from './responseMonitorResultNetwork';
import type { ResponseMonitorResultProcess } from './responseMonitorResultProcess';
import type { ResponseMonitorResultScheduler } from './responseMonitorResultScheduler';

export interface ResponseMonitorResult {
  host: ResponseMonitorResultHost;
  machine: string;
  network: ResponseMonitorResultNetwork;
  os: string;
  process: ResponseMonitorResultProcess;
  /** @nullable */
  sampleSeconds: number | null;
  sampledAt: string;
  scheduler: ResponseMonitorResultScheduler;
}
