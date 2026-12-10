/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type {
  ResponseCsrf
} from '../../model';

import { orvalRequest } from '../../../shared/api/orval';


type SecondParameter<T extends (...args: never) => unknown> = Parameters<T>[1];


  export const getCsrf = (

 options?: SecondParameter<typeof orvalRequest<ResponseCsrf>>,) => {
      return orvalRequest<ResponseCsrf>(
      {url: `/api/csrf`, method: 'GET'
    },
      options);
    }
  export type GetCsrfResult = NonNullable<Awaited<ReturnType<typeof getCsrf>>>
