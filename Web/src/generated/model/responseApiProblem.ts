/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type { ResponseApiProblemArgs } from './responseApiProblemArgs';
import type { ResponseApiProblemErrors } from './responseApiProblemErrors';

export interface ResponseApiProblem {
  args: ResponseApiProblemArgs;
  code: string;
  /** @nullable */
  currentVersion: number | null;
  details: unknown;
  error: string;
  errors: ResponseApiProblemErrors;
  status: number;
  title: string;
  traceId: string;
  type: string;
}
