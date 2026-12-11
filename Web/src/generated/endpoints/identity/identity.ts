/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type {
  ChangePasswordInput,
  ContactUpdateInput,
  ListSessionsParams,
  Login,
  MfaCodeInput,
  ProfileUpdateInput,
  ResetConfirmInput,
  ResetRequestInput,
  ResponseCurrentUser,
  ResponseImpersonateResult,
  ResponseMfaStart,
  ResponseMfaStatus,
  ResponsePagedSessionItem,
  ResponsePlatformSecuritySettings,
  ResponseProfileInfo,
  ResponseRecovery,
  SetupInput,
  UpdatePlatformSecuritySettingsBody
} from '../../model';

import { orvalRequest } from '../../../shared/api/orval';
import type { BodyType } from '../../../shared/api/orval';


type SecondParameter<T extends (...args: never) => unknown> = Parameters<T>[1];


  export const exitImpersonation = (

 options?: SecondParameter<typeof orvalRequest<ResponseImpersonateResult>>,) => {
      return orvalRequest<ResponseImpersonateResult>(
      {url: `/api/impersonate/exit`, method: 'POST'
    },
      options);
    }
  export const login = (
    loginBody: BodyType<Login>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/login`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: loginBody
    },
      options);
    }
  export const logout = (

 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/logout`, method: 'POST'
    },
      options);
    }
  export const getCurrentUser = (

 options?: SecondParameter<typeof orvalRequest<ResponseCurrentUser>>,) => {
      return orvalRequest<ResponseCurrentUser>(
      {url: `/api/me`, method: 'GET'
    },
      options);
    }
  export const startOidc = (

 options?: SecondParameter<typeof orvalRequest<unknown>>,) => {
      return orvalRequest<unknown>(
      {url: `/api/oidc`, method: 'GET'
    },
      options);
    }
  export const getPlatformSecuritySettings = (

 options?: SecondParameter<typeof orvalRequest<ResponsePlatformSecuritySettings>>,) => {
      return orvalRequest<ResponsePlatformSecuritySettings>(
      {url: `/api/platform/security`, method: 'GET'
    },
      options);
    }
  export const updatePlatformSecuritySettings = (
    updatePlatformSecuritySettingsBody: BodyType<UpdatePlatformSecuritySettingsBody>,
 options?: SecondParameter<typeof orvalRequest<ResponsePlatformSecuritySettings>>,) => {
      return orvalRequest<ResponsePlatformSecuritySettings>(
      {url: `/api/platform/security`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: updatePlatformSecuritySettingsBody
    },
      options);
    }
  export const getProfile = (

 options?: SecondParameter<typeof orvalRequest<ResponseProfileInfo>>,) => {
      return orvalRequest<ResponseProfileInfo>(
      {url: `/api/profile`, method: 'GET'
    },
      options);
    }
  export const updateProfile = (
    profileUpdateInput: BodyType<ProfileUpdateInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseProfileInfo>>,) => {
      return orvalRequest<ResponseProfileInfo>(
      {url: `/api/profile`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: profileUpdateInput
    },
      options);
    }
  export const updateProfileContact = (
    contactUpdateInput: BodyType<ContactUpdateInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseProfileInfo>>,) => {
      return orvalRequest<ResponseProfileInfo>(
      {url: `/api/profile/contact`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: contactUpdateInput
    },
      options);
    }
  export const changePassword = (
    changePasswordInput: BodyType<ChangePasswordInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/profile/password`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: changePasswordInput
    },
      options);
    }
  export const confirmPasswordReset = (
    resetConfirmInput: BodyType<ResetConfirmInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/reset/confirm`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: resetConfirmInput
    },
      options);
    }
  export const requestPasswordReset = (
    resetRequestInput: BodyType<ResetRequestInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/reset/request`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: resetRequestInput
    },
      options);
    }
  export const revokeAllSessions = (

 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/revoke`, method: 'POST'
    },
      options);
    }
  export const confirmMfaEnrollment = (
    mfaCodeInput: BodyType<MfaCodeInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseRecovery>>,) => {
      return orvalRequest<ResponseRecovery>(
      {url: `/api/security/enroll/confirm`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: mfaCodeInput
    },
      options);
    }
  export const startMfaEnrollment = (
    setupInput: BodyType<SetupInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseMfaStart>>,) => {
      return orvalRequest<ResponseMfaStart>(
      {url: `/api/security/enroll/start`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: setupInput
    },
      options);
    }
  export const rotateRecoveryCodes = (
    mfaCodeInput: BodyType<MfaCodeInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseRecovery>>,) => {
      return orvalRequest<ResponseRecovery>(
      {url: `/api/security/recovery/rotate`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: mfaCodeInput
    },
      options);
    }
  export const listSessions = (
    params?: ListSessionsParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedSessionItem>>,) => {
      return orvalRequest<ResponsePagedSessionItem>(
      {url: `/api/security/sessions`, method: 'GET',
        params
    },
      options);
    }
  export const revokeSession = (
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/security/sessions/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const getMfaStatus = (

 options?: SecondParameter<typeof orvalRequest<ResponseMfaStatus>>,) => {
      return orvalRequest<ResponseMfaStatus>(
      {url: `/api/security/status`, method: 'GET'
    },
      options);
    }
  export const verifyMfa = (
    mfaCodeInput: BodyType<MfaCodeInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/security/verify`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: mfaCodeInput
    },
      options);
    }
  export type ExitImpersonationResult = NonNullable<Awaited<ReturnType<typeof exitImpersonation>>>
export type LoginResult = NonNullable<Awaited<ReturnType<typeof login>>>
export type LogoutResult = NonNullable<Awaited<ReturnType<typeof logout>>>
export type GetCurrentUserResult = NonNullable<Awaited<ReturnType<typeof getCurrentUser>>>
export type StartOidcResult = NonNullable<Awaited<ReturnType<typeof startOidc>>>
export type GetPlatformSecuritySettingsResult = NonNullable<Awaited<ReturnType<typeof getPlatformSecuritySettings>>>
export type UpdatePlatformSecuritySettingsResult = NonNullable<Awaited<ReturnType<typeof updatePlatformSecuritySettings>>>
export type GetProfileResult = NonNullable<Awaited<ReturnType<typeof getProfile>>>
export type UpdateProfileResult = NonNullable<Awaited<ReturnType<typeof updateProfile>>>
export type UpdateProfileContactResult = NonNullable<Awaited<ReturnType<typeof updateProfileContact>>>
export type ChangePasswordResult = NonNullable<Awaited<ReturnType<typeof changePassword>>>
export type ConfirmPasswordResetResult = NonNullable<Awaited<ReturnType<typeof confirmPasswordReset>>>
export type RequestPasswordResetResult = NonNullable<Awaited<ReturnType<typeof requestPasswordReset>>>
export type RevokeAllSessionsResult = NonNullable<Awaited<ReturnType<typeof revokeAllSessions>>>
export type ConfirmMfaEnrollmentResult = NonNullable<Awaited<ReturnType<typeof confirmMfaEnrollment>>>
export type StartMfaEnrollmentResult = NonNullable<Awaited<ReturnType<typeof startMfaEnrollment>>>
export type RotateRecoveryCodesResult = NonNullable<Awaited<ReturnType<typeof rotateRecoveryCodes>>>
export type ListSessionsResult = NonNullable<Awaited<ReturnType<typeof listSessions>>>
export type RevokeSessionResult = NonNullable<Awaited<ReturnType<typeof revokeSession>>>
export type GetMfaStatusResult = NonNullable<Awaited<ReturnType<typeof getMfaStatus>>>
export type VerifyMfaResult = NonNullable<Awaited<ReturnType<typeof verifyMfa>>>
