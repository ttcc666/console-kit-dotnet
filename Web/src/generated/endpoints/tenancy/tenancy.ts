/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type {
  AdminResetPasswordInput,
  AssignRoleGroupInput,
  BatchTenantsInput,
  BatchUsersInput,
  ClaimInput,
  CompleteInput,
  ConfirmationInput,
  CreateDepartmentsBody,
  CreateInvitationBody,
  CreateRolesBody,
  EditTenant,
  GetTenantOwnersParams,
  InviteAcceptInput,
  ListAllTenantPackagesParams,
  ListDepartmentsParams,
  ListDirectoryMembersParams,
  ListEnhancedMembersParams,
  ListInvitationsParams,
  ListMembersParams,
  ListPlatformUsersParams,
  ListPositionsParams,
  ListRoleMembersParams,
  ListRolesParams,
  ListSavedQueriesParams,
  ListTenantPackagesParams,
  ListTenantsParams,
  ManagerFlagInput,
  MemberDepartmentsInput,
  NewTenant,
  OnboardInput,
  PlanInput,
  ResponseCountResult,
  ResponseDirectoryPage,
  ResponseIdNameList,
  ResponseIdResult,
  ResponseImpersonateResult,
  ResponseInviteLink,
  ResponseJoined,
  ResponseMemberOptionList,
  ResponseMemberOptions,
  ResponseOrganizationTree,
  ResponseOwnership,
  ResponsePagedEnhancedMemberItem,
  ResponsePagedInviteItem,
  ResponsePagedPlatformUser,
  ResponsePagedPositionItem,
  ResponsePagedRoleMemberItem,
  ResponsePagedTenantItem,
  ResponsePagedTenantPackageItem,
  ResponsePermissionInspection,
  ResponsePermissionInventory,
  ResponseResourcePage,
  ResponseResourceSaved,
  ResponseRoleGroupList,
  ResponseSavedQueryList,
  ResponseTenantClaim,
  ResponseTenantLifecycleResult,
  ResponseTenantLink,
  ResponseTenantPackageOptionList,
  ResponseWorkspaceContext,
  RoleGroupInput,
  SavePositionBody,
  SavedQueryInput,
  TenantPackageInput,
  TransferDepartmentInput,
  TransferInput,
  UpdateDepartmentsBody,
  UpdateMembersBody,
  UpdateRolesBody
} from '../../model';

import { orvalRequest } from '../../../shared/api/orval';
import type { BodyType } from '../../../shared/api/orval';


type SecondParameter<T extends (...args: never) => unknown> = Parameters<T>[1];


  export const acceptInvitation = (
    inviteAcceptInput: BodyType<InviteAcceptInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseJoined>>,) => {
      return orvalRequest<ResponseJoined>(
      {url: `/api/invite/accept`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: inviteAcceptInput
    },
      options);
    }
  export const listTenantPackages = (
    params?: ListTenantPackagesParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedTenantPackageItem>>,) => {
      return orvalRequest<ResponsePagedTenantPackageItem>(
      {url: `/api/platform/tenant-packages`, method: 'GET',
        params
    },
      options);
    }
  export const createTenantPackage = (
    tenantPackageInput: BodyType<TenantPackageInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdResult>>,) => {
      return orvalRequest<ResponseIdResult>(
      {url: `/api/platform/tenant-packages`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: tenantPackageInput
    },
      options);
    }
  export const listAllTenantPackages = (
    params?: ListAllTenantPackagesParams,
 options?: SecondParameter<typeof orvalRequest<ResponseTenantPackageOptionList>>,) => {
      return orvalRequest<ResponseTenantPackageOptionList>(
      {url: `/api/platform/tenant-packages/all`, method: 'GET',
        params
    },
      options);
    }
  export const deleteTenantPackage = (
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/tenant-packages/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const updateTenantPackage = (
    id: string,
    tenantPackageInput: BodyType<TenantPackageInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/tenant-packages/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: tenantPackageInput
    },
      options);
    }
  export const batchAddPackageTenants = (
    id: string,
    batchTenantsInput: BodyType<BatchTenantsInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseCountResult>>,) => {
      return orvalRequest<ResponseCountResult>(
      {url: `/api/platform/tenant-packages/${encodeURIComponent(String(id))}/tenants/batch-add`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: batchTenantsInput
    },
      options);
    }
  export const batchRemovePackageTenants = (
    id: string,
    batchTenantsInput: BodyType<BatchTenantsInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseCountResult>>,) => {
      return orvalRequest<ResponseCountResult>(
      {url: `/api/platform/tenant-packages/${encodeURIComponent(String(id))}/tenants/batch-remove`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: batchTenantsInput
    },
      options);
    }
  export const listTenants = (
    params?: ListTenantsParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedTenantItem>>,) => {
      return orvalRequest<ResponsePagedTenantItem>(
      {url: `/api/platform/tenants`, method: 'GET',
        params
    },
      options);
    }
  export const createTenant = (
    newTenant: BodyType<NewTenant>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdResult>>,) => {
      return orvalRequest<ResponseIdResult>(
      {url: `/api/platform/tenants`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: newTenant
    },
      options);
    }
  export const listAllTenants = (

 options?: SecondParameter<typeof orvalRequest<ResponseIdNameList>>,) => {
      return orvalRequest<ResponseIdNameList>(
      {url: `/api/platform/tenants/all`, method: 'GET'
    },
      options);
    }
  export const onboardTenant = (
    onboardInput: BodyType<OnboardInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseTenantLink>>,) => {
      return orvalRequest<ResponseTenantLink>(
      {url: `/api/platform/tenants/onboarding`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: onboardInput
    },
      options);
    }
  export const updateTenant = (
    tenant: string,
    editTenant: BodyType<EditTenant>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/tenants/${encodeURIComponent(String(tenant))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: editTenant
    },
      options);
    }
  export const archiveTenant = (
    tenant: string,
    confirmationInput: BodyType<ConfirmationInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/tenants/${encodeURIComponent(String(tenant))}/archive`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: confirmationInput
    },
      options);
    }
  export const exportTenant = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<Blob>>,) => {
      return orvalRequest<Blob>(
      {url: `/api/platform/tenants/${encodeURIComponent(String(tenant))}/export`, method: 'GET',
        responseType: 'blob'
    },
      options);
    }
  export const impersonateTenantAdmin = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseImpersonateResult>>,) => {
      return orvalRequest<ResponseImpersonateResult>(
      {url: `/api/platform/tenants/${encodeURIComponent(String(tenant))}/impersonate-admin`, method: 'POST'
    },
      options);
    }
  export const getTenantLifecycle = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseTenantLifecycleResult>>,) => {
      return orvalRequest<ResponseTenantLifecycleResult>(
      {url: `/api/platform/tenants/${encodeURIComponent(String(tenant))}/lifecycle`, method: 'GET'
    },
      options);
    }
  export const reissueOnboarding = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseTenantLink>>,) => {
      return orvalRequest<ResponseTenantLink>(
      {url: `/api/platform/tenants/${encodeURIComponent(String(tenant))}/onboarding/reissue`, method: 'POST'
    },
      options);
    }
  export const setTenantPlan = (
    tenant: string,
    planInput: BodyType<PlanInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseTenantLifecycleResult>>,) => {
      return orvalRequest<ResponseTenantLifecycleResult>(
      {url: `/api/platform/tenants/${encodeURIComponent(String(tenant))}/plan`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: planInput
    },
      options);
    }
  export const restoreTenant = (
    tenant: string,
    confirmationInput: BodyType<ConfirmationInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/tenants/${encodeURIComponent(String(tenant))}/restore`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: confirmationInput
    },
      options);
    }
  export const listPlatformUsers = (
    params?: ListPlatformUsersParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedPlatformUser>>,) => {
      return orvalRequest<ResponsePagedPlatformUser>(
      {url: `/api/platform/users`, method: 'GET',
        params
    },
      options);
    }
  export const getWorkspaceContext = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseWorkspaceContext>>,) => {
      return orvalRequest<ResponseWorkspaceContext>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/context`, method: 'GET'
    },
      options);
    }
  export const listDepartments = (
    tenant: string,
    params?: ListDepartmentsParams,
 options?: SecondParameter<typeof orvalRequest<ResponseResourcePage>>,) => {
      return orvalRequest<ResponseResourcePage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/departments`, method: 'GET',
        params
    },
      options);
    }
  export const createDepartments = (
    tenant: string,
    createDepartmentsBody: BodyType<CreateDepartmentsBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/departments`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: createDepartmentsBody
    },
      options);
    }
  export const updateDepartments = (
    tenant: string,
    id: string,
    updateDepartmentsBody: BodyType<UpdateDepartmentsBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/departments/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: updateDepartmentsBody
    },
      options);
    }
  export const listDirectoryMembers = (
    tenant: string,
    params?: ListDirectoryMembersParams,
 options?: SecondParameter<typeof orvalRequest<ResponseDirectoryPage>>,) => {
      return orvalRequest<ResponseDirectoryPage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/directory/members`, method: 'GET',
        params
    },
      options);
    }
  export const listInvitations = (
    tenant: string,
    params?: ListInvitationsParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedInviteItem>>,) => {
      return orvalRequest<ResponsePagedInviteItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/invitations`, method: 'GET',
        params
    },
      options);
    }
  export const revokeInvitation = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/invitations/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const createInvitation = (
    tenant: string,
    createInvitationBody: BodyType<CreateInvitationBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseInviteLink>>,) => {
      return orvalRequest<ResponseInviteLink>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/invite`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: createInvitationBody
    },
      options);
    }
  /**
 * @summary Load tenant-scoped department, role and position options for editing members.
 */
export const getMemberEditOptions = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseMemberOptions>>,) => {
      return orvalRequest<ResponseMemberOptions>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/member-edit-options`, method: 'GET'
    },
      options);
    }
  export const listMembers = (
    tenant: string,
    params?: ListMembersParams,
 options?: SecondParameter<typeof orvalRequest<ResponseResourcePage>>,) => {
      return orvalRequest<ResponseResourcePage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members`, method: 'GET',
        params
    },
      options);
    }
  export const listAllMembers = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseMemberOptionList>>,) => {
      return orvalRequest<ResponseMemberOptionList>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/all`, method: 'GET'
    },
      options);
    }
  export const listEnhancedMembers = (
    tenant: string,
    params?: ListEnhancedMembersParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedEnhancedMemberItem>>,) => {
      return orvalRequest<ResponsePagedEnhancedMemberItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/enhanced`, method: 'GET',
        params
    },
      options);
    }
  export const transferMembersDepartment = (
    tenant: string,
    transferDepartmentInput: BodyType<TransferDepartmentInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseCountResult>>,) => {
      return orvalRequest<ResponseCountResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/transfer-department`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: transferDepartmentInput
    },
      options);
    }
  export const updateMembers = (
    tenant: string,
    id: string,
    updateMembersBody: BodyType<UpdateMembersBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: updateMembersBody
    },
      options);
    }
  export const setMemberDepartments = (
    tenant: string,
    id: string,
    memberDepartmentsInput: BodyType<MemberDepartmentsInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/${encodeURIComponent(String(id))}/departments`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: memberDepartmentsInput
    },
      options);
    }
  export const impersonateMember = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<ResponseImpersonateResult>>,) => {
      return orvalRequest<ResponseImpersonateResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/${encodeURIComponent(String(id))}/impersonate`, method: 'POST'
    },
      options);
    }
  export const setMemberManager = (
    tenant: string,
    id: string,
    managerFlagInput: BodyType<ManagerFlagInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/${encodeURIComponent(String(id))}/manager`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: managerFlagInput
    },
      options);
    }
  export const purgeMember = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/${encodeURIComponent(String(id))}/purge`, method: 'DELETE'
    },
      options);
    }
  export const recycleMember = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/${encodeURIComponent(String(id))}/recycle`, method: 'POST'
    },
      options);
    }
  export const adminResetMemberPassword = (
    tenant: string,
    id: string,
    adminResetPasswordInput: BodyType<AdminResetPasswordInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/${encodeURIComponent(String(id))}/reset-password`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: adminResetPasswordInput
    },
      options);
    }
  export const restoreMember = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/members/${encodeURIComponent(String(id))}/restore`, method: 'POST'
    },
      options);
    }
  export const getOrgTree = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseOrganizationTree>>,) => {
      return orvalRequest<ResponseOrganizationTree>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/org-tree`, method: 'GET'
    },
      options);
    }
  export const getTenantOwners = (
    tenant: string,
    params?: GetTenantOwnersParams,
 options?: SecondParameter<typeof orvalRequest<ResponseOwnership>>,) => {
      return orvalRequest<ResponseOwnership>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/ownership`, method: 'GET',
        params
    },
      options);
    }
  export const transferOwnership = (
    tenant: string,
    transferInput: BodyType<TransferInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/ownership`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: transferInput
    },
      options);
    }
  /**
 * @summary Inventory permission codes and API route metadata; catalogue rows are not authorization.
 */
export const getPermissionCatalog = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponsePermissionInventory>>,) => {
      return orvalRequest<ResponsePermissionInventory>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/permission-catalog`, method: 'GET'
    },
      options);
    }
  export const inspectPermissions = (
    tenant: string,
    memberId: string,
 options?: SecondParameter<typeof orvalRequest<ResponsePermissionInspection>>,) => {
      return orvalRequest<ResponsePermissionInspection>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/permissions/${encodeURIComponent(String(memberId))}`, method: 'GET'
    },
      options);
    }
  export const listPositions = (
    tenant: string,
    params?: ListPositionsParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedPositionItem>>,) => {
      return orvalRequest<ResponsePagedPositionItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/positions`, method: 'GET',
        params
    },
      options);
    }
  export const deletePosition = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/positions/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const savePosition = (
    tenant: string,
    id: string,
    savePositionBody: BodyType<SavePositionBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdResult>>,) => {
      return orvalRequest<ResponseIdResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/positions/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: savePositionBody
    },
      options);
    }
  export const listRoleGroups = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseRoleGroupList>>,) => {
      return orvalRequest<ResponseRoleGroupList>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/role-groups`, method: 'GET'
    },
      options);
    }
  export const createRoleGroup = (
    tenant: string,
    roleGroupInput: BodyType<RoleGroupInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdResult>>,) => {
      return orvalRequest<ResponseIdResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/role-groups`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: roleGroupInput
    },
      options);
    }
  export const deleteRoleGroup = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/role-groups/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const updateRoleGroup = (
    tenant: string,
    id: string,
    roleGroupInput: BodyType<RoleGroupInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/role-groups/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: roleGroupInput
    },
      options);
    }
  export const listRoles = (
    tenant: string,
    params?: ListRolesParams,
 options?: SecondParameter<typeof orvalRequest<ResponseResourcePage>>,) => {
      return orvalRequest<ResponseResourcePage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/roles`, method: 'GET',
        params
    },
      options);
    }
  export const createRoles = (
    tenant: string,
    createRolesBody: BodyType<CreateRolesBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/roles`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: createRolesBody
    },
      options);
    }
  export const listAllRoles = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseIdNameList>>,) => {
      return orvalRequest<ResponseIdNameList>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/roles/all`, method: 'GET'
    },
      options);
    }
  export const updateRoles = (
    tenant: string,
    id: string,
    updateRolesBody: BodyType<UpdateRolesBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/roles/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: updateRolesBody
    },
      options);
    }
  export const assignRoleGroup = (
    tenant: string,
    id: string,
    assignRoleGroupInput: BodyType<AssignRoleGroupInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/roles/${encodeURIComponent(String(id))}/group`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: assignRoleGroupInput
    },
      options);
    }
  export const listRoleMembers = (
    tenant: string,
    id: string,
    params?: ListRoleMembersParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedRoleMemberItem>>,) => {
      return orvalRequest<ResponsePagedRoleMemberItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/roles/${encodeURIComponent(String(id))}/members`, method: 'GET',
        params
    },
      options);
    }
  export const batchAddRoleMembers = (
    tenant: string,
    id: string,
    batchUsersInput: BodyType<BatchUsersInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseCountResult>>,) => {
      return orvalRequest<ResponseCountResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/roles/${encodeURIComponent(String(id))}/members/batch-add`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: batchUsersInput
    },
      options);
    }
  export const batchRemoveRoleMembers = (
    tenant: string,
    id: string,
    batchUsersInput: BodyType<BatchUsersInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseCountResult>>,) => {
      return orvalRequest<ResponseCountResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/roles/${encodeURIComponent(String(id))}/members/batch-remove`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: batchUsersInput
    },
      options);
    }
  export const listSavedQueries = (
    tenant: string,
    params?: ListSavedQueriesParams,
 options?: SecondParameter<typeof orvalRequest<ResponseSavedQueryList>>,) => {
      return orvalRequest<ResponseSavedQueryList>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/saved-queries`, method: 'GET',
        params
    },
      options);
    }
  export const createSavedQuery = (
    tenant: string,
    savedQueryInput: BodyType<SavedQueryInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdResult>>,) => {
      return orvalRequest<ResponseIdResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/saved-queries`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: savedQueryInput
    },
      options);
    }
  export const deleteSavedQuery = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/saved-queries/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const claimOnboarding = (
    claimInput: BodyType<ClaimInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseTenantClaim>>,) => {
      return orvalRequest<ResponseTenantClaim>(
      {url: `/api/tenant-onboarding/claim`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: claimInput
    },
      options);
    }
  export const completeOnboarding = (
    completeInput: BodyType<CompleteInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseJoined>>,) => {
      return orvalRequest<ResponseJoined>(
      {url: `/api/tenant-onboarding/complete`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: completeInput
    },
      options);
    }
  export type AcceptInvitationResult = NonNullable<Awaited<ReturnType<typeof acceptInvitation>>>
export type ListTenantPackagesResult = NonNullable<Awaited<ReturnType<typeof listTenantPackages>>>
export type CreateTenantPackageResult = NonNullable<Awaited<ReturnType<typeof createTenantPackage>>>
export type ListAllTenantPackagesResult = NonNullable<Awaited<ReturnType<typeof listAllTenantPackages>>>
export type DeleteTenantPackageResult = NonNullable<Awaited<ReturnType<typeof deleteTenantPackage>>>
export type UpdateTenantPackageResult = NonNullable<Awaited<ReturnType<typeof updateTenantPackage>>>
export type BatchAddPackageTenantsResult = NonNullable<Awaited<ReturnType<typeof batchAddPackageTenants>>>
export type BatchRemovePackageTenantsResult = NonNullable<Awaited<ReturnType<typeof batchRemovePackageTenants>>>
export type ListTenantsResult = NonNullable<Awaited<ReturnType<typeof listTenants>>>
export type CreateTenantResult = NonNullable<Awaited<ReturnType<typeof createTenant>>>
export type ListAllTenantsResult = NonNullable<Awaited<ReturnType<typeof listAllTenants>>>
export type OnboardTenantResult = NonNullable<Awaited<ReturnType<typeof onboardTenant>>>
export type UpdateTenantResult = NonNullable<Awaited<ReturnType<typeof updateTenant>>>
export type ArchiveTenantResult = NonNullable<Awaited<ReturnType<typeof archiveTenant>>>
export type ExportTenantResult = NonNullable<Awaited<ReturnType<typeof exportTenant>>>
export type ImpersonateTenantAdminResult = NonNullable<Awaited<ReturnType<typeof impersonateTenantAdmin>>>
export type GetTenantLifecycleResult = NonNullable<Awaited<ReturnType<typeof getTenantLifecycle>>>
export type ReissueOnboardingResult = NonNullable<Awaited<ReturnType<typeof reissueOnboarding>>>
export type SetTenantPlanResult = NonNullable<Awaited<ReturnType<typeof setTenantPlan>>>
export type RestoreTenantResult = NonNullable<Awaited<ReturnType<typeof restoreTenant>>>
export type ListPlatformUsersResult = NonNullable<Awaited<ReturnType<typeof listPlatformUsers>>>
export type GetWorkspaceContextResult = NonNullable<Awaited<ReturnType<typeof getWorkspaceContext>>>
export type ListDepartmentsResult = NonNullable<Awaited<ReturnType<typeof listDepartments>>>
export type CreateDepartmentsResult = NonNullable<Awaited<ReturnType<typeof createDepartments>>>
export type UpdateDepartmentsResult = NonNullable<Awaited<ReturnType<typeof updateDepartments>>>
export type ListDirectoryMembersResult = NonNullable<Awaited<ReturnType<typeof listDirectoryMembers>>>
export type ListInvitationsResult = NonNullable<Awaited<ReturnType<typeof listInvitations>>>
export type RevokeInvitationResult = NonNullable<Awaited<ReturnType<typeof revokeInvitation>>>
export type CreateInvitationResult = NonNullable<Awaited<ReturnType<typeof createInvitation>>>
export type GetMemberEditOptionsResult = NonNullable<Awaited<ReturnType<typeof getMemberEditOptions>>>
export type ListMembersResult = NonNullable<Awaited<ReturnType<typeof listMembers>>>
export type ListAllMembersResult = NonNullable<Awaited<ReturnType<typeof listAllMembers>>>
export type ListEnhancedMembersResult = NonNullable<Awaited<ReturnType<typeof listEnhancedMembers>>>
export type TransferMembersDepartmentResult = NonNullable<Awaited<ReturnType<typeof transferMembersDepartment>>>
export type UpdateMembersResult = NonNullable<Awaited<ReturnType<typeof updateMembers>>>
export type SetMemberDepartmentsResult = NonNullable<Awaited<ReturnType<typeof setMemberDepartments>>>
export type ImpersonateMemberResult = NonNullable<Awaited<ReturnType<typeof impersonateMember>>>
export type SetMemberManagerResult = NonNullable<Awaited<ReturnType<typeof setMemberManager>>>
export type PurgeMemberResult = NonNullable<Awaited<ReturnType<typeof purgeMember>>>
export type RecycleMemberResult = NonNullable<Awaited<ReturnType<typeof recycleMember>>>
export type AdminResetMemberPasswordResult = NonNullable<Awaited<ReturnType<typeof adminResetMemberPassword>>>
export type RestoreMemberResult = NonNullable<Awaited<ReturnType<typeof restoreMember>>>
export type GetOrgTreeResult = NonNullable<Awaited<ReturnType<typeof getOrgTree>>>
export type GetTenantOwnersResult = NonNullable<Awaited<ReturnType<typeof getTenantOwners>>>
export type TransferOwnershipResult = NonNullable<Awaited<ReturnType<typeof transferOwnership>>>
export type GetPermissionCatalogResult = NonNullable<Awaited<ReturnType<typeof getPermissionCatalog>>>
export type InspectPermissionsResult = NonNullable<Awaited<ReturnType<typeof inspectPermissions>>>
export type ListPositionsResult = NonNullable<Awaited<ReturnType<typeof listPositions>>>
export type DeletePositionResult = NonNullable<Awaited<ReturnType<typeof deletePosition>>>
export type SavePositionResult = NonNullable<Awaited<ReturnType<typeof savePosition>>>
export type ListRoleGroupsResult = NonNullable<Awaited<ReturnType<typeof listRoleGroups>>>
export type CreateRoleGroupResult = NonNullable<Awaited<ReturnType<typeof createRoleGroup>>>
export type DeleteRoleGroupResult = NonNullable<Awaited<ReturnType<typeof deleteRoleGroup>>>
export type UpdateRoleGroupResult = NonNullable<Awaited<ReturnType<typeof updateRoleGroup>>>
export type ListRolesResult = NonNullable<Awaited<ReturnType<typeof listRoles>>>
export type CreateRolesResult = NonNullable<Awaited<ReturnType<typeof createRoles>>>
export type ListAllRolesResult = NonNullable<Awaited<ReturnType<typeof listAllRoles>>>
export type UpdateRolesResult = NonNullable<Awaited<ReturnType<typeof updateRoles>>>
export type AssignRoleGroupResult = NonNullable<Awaited<ReturnType<typeof assignRoleGroup>>>
export type ListRoleMembersResult = NonNullable<Awaited<ReturnType<typeof listRoleMembers>>>
export type BatchAddRoleMembersResult = NonNullable<Awaited<ReturnType<typeof batchAddRoleMembers>>>
export type BatchRemoveRoleMembersResult = NonNullable<Awaited<ReturnType<typeof batchRemoveRoleMembers>>>
export type ListSavedQueriesResult = NonNullable<Awaited<ReturnType<typeof listSavedQueries>>>
export type CreateSavedQueryResult = NonNullable<Awaited<ReturnType<typeof createSavedQuery>>>
export type DeleteSavedQueryResult = NonNullable<Awaited<ReturnType<typeof deleteSavedQuery>>>
export type ClaimOnboardingResult = NonNullable<Awaited<ReturnType<typeof claimOnboarding>>>
export type CompleteOnboardingResult = NonNullable<Awaited<ReturnType<typeof completeOnboarding>>>
