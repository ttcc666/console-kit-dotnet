/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseMonitorResultNetworkInterfacesItem } from './responseMonitorResultNetworkInterfacesItem';

export type ResponseMonitorResultNetwork = {
  interfaces: ResponseMonitorResultNetworkInterfacesItem[];
  rateInterfaceCount: number;
  /** @nullable */
  receiveBytesPerSecond: number | null;
  /** @nullable */
  receivedBytes: number | null;
  scope: string;
  /** @nullable */
  sendBytesPerSecond: number | null;
  /** @nullable */
  sentBytes: number | null;
};
