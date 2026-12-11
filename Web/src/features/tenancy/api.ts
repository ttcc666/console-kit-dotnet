// 定义邀请、租户套餐、成员中心及角色组的请求响应契约，集中校验服务端返回值。
import type { Translator } from '@/shared/workspace-context';
import { getTenantMenuTemplate } from '@/generated/endpoints/configuration/configuration';
import {
  adminResetMemberPassword,
  archiveTenant,
  assignRoleGroup,
  batchAddPackageTenants,
  batchAddRoleMembers,
  batchRemovePackageTenants,
  batchRemoveRoleMembers,
  createInvitation,
  createRoleGroup,
  createSavedQuery,
  createTenant,
  createTenantPackage,
  deletePosition,
  deleteRoleGroup,
  deleteSavedQuery,
  deleteTenantPackage,
  exportTenant,
  getMemberEditOptions,
  getOrgTree,
  getPermissionCatalog,
  getTenantLifecycle,
  getTenantOwners,
  impersonateMember,
  impersonateTenantAdmin,
  inspectPermissions,
  listAllMembers,
  listAllRoles,
  listAllTenantPackages,
  listAllTenants,
  listDirectoryMembers,
  listEnhancedMembers,
  listInvitations,
  listPlatformUsers,
  listPositions,
  listRoleGroups,
  listRoleMembers,
  listSavedQueries,
  listTenantPackages,
  listTenants,
  onboardTenant,
  purgeMember,
  recycleMember,
  reissueOnboarding,
  restoreMember,
  restoreTenant,
  revokeInvitation,
  savePosition,
  setMemberDepartments,
  setMemberManager,
  setTenantPlan,
  transferMembersDepartment,
  transferOwnership,
  updateTenant,
  updateTenantPackage,
} from '@/generated/endpoints/tenancy/tenancy';
import type {
  AdminResetPasswordInput,
  AssignRoleGroupInput,
  BatchUsersInput,
  EditTenant,
  GetTenantOwnersParams,
  ListDirectoryMembersParams,
  ListEnhancedMembersParams,
  ListInvitationsParams,
  ListPlatformUsersParams,
  ListPositionsParams,
  ListRoleMembersParams,
  ListTenantPackagesParams,
  ListTenantsParams,
  MemberDepartmentsInput,
  NewTenant,
  OnboardInput,
  PlanInput,
  ResponseDirectoryPage,
  ResponseOrganizationTree,
  ResponseOwnership,
  ResponsePagedInviteItem,
  ResponsePagedPlatformUser,
  ResponsePagedPositionItem,
  ResponsePagedTenantItem,
  ResponsePermissionInspection,
  ResponsePermissionInventory,
  ResponseTenantLifecycleResult,
  ResponseTenantLink,
  ResponseTenantPackageOptionListItemsItem,
  RoleGroupInput,
  SavePositionBody,
  SavedQueryInput,
  TenantPackageInput,
  TransferDepartmentInput,
} from '@/generated/model';
import { saveBlob } from '@/shared/api/client';
import { pageSchema } from '@/shared/api/contracts';
import { tenantFromBase } from '@/shared/api/operation';
import { z } from 'zod';

export type {
  AdminResetPasswordInput,
  AssignRoleGroupInput,
  BatchUsersInput,
  EditTenant,
  GetTenantOwnersParams,
  ListDirectoryMembersParams,
  ListEnhancedMembersParams,
  ListInvitationsParams,
  ListPlatformUsersParams,
  ListPositionsParams,
  ListRoleMembersParams,
  ListTenantPackagesParams,
  ListTenantsParams,
  MemberDepartmentsInput,
  NewTenant,
  OnboardInput,
  PlanInput,
  ResponseDirectoryPage,
  ResponseOrganizationTree,
  ResponseOwnership,
  ResponsePagedInviteItem,
  ResponsePagedPlatformUser,
  ResponsePagedPositionItem,
  ResponsePagedTenantItem,
  ResponsePermissionInspection,
  ResponsePermissionInventory,
  ResponseTenantLifecycleResult,
  ResponseTenantLink,
  ResponseTenantPackageOptionListItemsItem,
  RoleGroupInput,
  SavePositionBody,
  SavedQueryInput,
  TenantPackageInput,
  TransferDepartmentInput,
};

export function createInviteSchema(t: Translator = (key) => key) {
  return z.object({
    email: z.email(t('tenancy.invitations.validation_email')),
  });
}
export const inviteSchema = createInviteSchema();
export type InviteForm = z.infer<typeof inviteSchema>;
/**
 * 从租户路径解析目标，创建邀请并校验返回链接具有预期的令牌片段格式。
 * @param base - 当前租户的 API 根路径，供请求构造租户内资源地址。
 * @param input - 已通过表单校验的邀请数据。
 * @returns 含邀请相对路径的结果；无效响应会被契约校验拒绝。
 * @throws 接口拒绝请求或响应与约定的数据结构不符时，返回的 Promise 被拒绝。
 */
export async function issueInvitation(base: string, input: InviteForm) {
  return z
    .object({ path: z.string().regex(/^\/auth\/invite#token=/) })
    .parse(await createInvitation(tenantFromBase(base), input));
}

export const idNameItemSchema = z.object({ id: z.string(), name: z.string() });
export const idNameListSchema = z.object({ items: z.array(idNameItemSchema) });
export type IdNameItem = z.infer<typeof idNameItemSchema>;

export const tenantPackageItemSchema = z.object({
  id: z.string(),
  code: z.string(),
  name: z.string(),
  description: z.string().nullable(),
  maxMembers: z.number().int().nullable(),
  menuNodeIds: z.array(z.string()),
  tenantIds: z.array(z.string()),
  enabled: z.boolean(),
  createdAt: z.number(),
});
export const tenantPackagePageSchema = pageSchema(tenantPackageItemSchema);
export type TenantPackageItem = z.infer<typeof tenantPackageItemSchema>;
export type TenantPackagePage = z.infer<typeof tenantPackagePageSchema>;

const menuTemplateItemSchema = z
  .object({
    id: z.string(),
    label: z.string(),
    kind: z.string(),
    parentId: z.string().nullable(),
  })
  .loose();
export const menuTemplateTreeSchema = z.object({ items: z.array(menuTemplateItemSchema) });

/**
 * 分页查询租户套餐并按契约校验响应。
 * @param params - 分页及关键词筛选参数。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的租户套餐分页结果。
 */
export async function fetchTenantPackages(params: ListTenantPackagesParams, signal?: AbortSignal) {
  return tenantPackagePageSchema.parse(await listTenantPackages(params, { signal }));
}

/**
 * 读取全部租户简要选项，用于套餐绑定企业。
 * @param signal - 可选的请求取消信号。
 * @returns 含租户 ID 与名称列表的校验结果。
 */
export async function fetchAllTenants(signal?: AbortSignal) {
  return idNameListSchema.parse(await listAllTenants({ signal }));
}

/**
 * 读取租户默认菜单模板节点，用于配置套餐菜单权限。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的菜单模板树数据。
 */
export async function fetchTenantMenuTemplate(signal?: AbortSignal) {
  return menuTemplateTreeSchema.parse(await getTenantMenuTemplate({ signal }));
}

/**
 * 创建或更新租户套餐。
 * @param id - 已有套餐 ID；新增时传 null。
 * @param input - 套餐表单提交正文。
 * @returns 操作完成的 Promise。
 */
export function saveTenantPackage(id: string | null, input: TenantPackageInput) {
  return id ? updateTenantPackage(id, input) : createTenantPackage(input);
}

/**
 * 删除指定租户套餐。
 * @param id - 目标套餐 ID。
 * @returns 删除完成的 Promise。
 */
export function removeTenantPackage(id: string) {
  return deleteTenantPackage(id);
}

/**
 * 批量将企业绑定到指定套餐。
 * @param id - 目标套餐 ID。
 * @param tenantIds - 要绑定的企业 ID 列表。
 * @returns 批量添加结果。
 */
export function bindPackageTenants(id: string, tenantIds: string[]) {
  return batchAddPackageTenants(id, { tenantIds });
}

/**
 * 批量从指定套餐移除已绑定的企业。
 * @param id - 目标套餐 ID。
 * @param tenantIds - 要移除的企业 ID 列表。
 * @returns 批量移除结果。
 */
export function unbindPackageTenants(id: string, tenantIds: string[]) {
  return batchRemovePackageTenants(id, { tenantIds });
}

export const departmentOptionSchema = z.object({
  id: z.string(),
  name: z.string(),
  parentId: z.string().nullable(),
});
export const orgTreeSchema = z.object({ flatItems: z.array(departmentOptionSchema) });
export const memberEditOptionsSchema = z.object({ roles: z.array(idNameItemSchema) });
export const savedQueryItemSchema = z.object({
  id: z.string(),
  name: z.string(),
  scope: z.string(),
  filtersJson: z.string(),
  createdAt: z.number(),
});
export const savedQueryListSchema = z.object({ items: z.array(savedQueryItemSchema) });
export const enhancedMemberItemSchema = z.object({
  id: z.string(),
  email: z.string(),
  owner: z.boolean(),
  active: z.boolean(),
  isManager: z.boolean(),
  online: z.boolean(),
  deletedAt: z.number().nullable(),
  department: z.string().nullable(),
  departmentName: z.string().nullable(),
  departmentIds: z.array(z.string()),
  departmentNames: z.array(z.string()),
  roles: z.array(idNameItemSchema),
});
export const enhancedMemberPageSchema = pageSchema(enhancedMemberItemSchema);

export type DepartmentOption = z.infer<typeof departmentOptionSchema>;
export type SavedQueryItem = z.infer<typeof savedQueryItemSchema>;
export type EnhancedMemberItem = z.infer<typeof enhancedMemberItemSchema>;
export type EnhancedMemberPage = z.infer<typeof enhancedMemberPageSchema>;

/**
 * 读取租户组织树并校验扁平部门列表。
 * @param base - 当前租户的 API 根路径。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的组织树数据。
 */
export async function fetchOrgTree(base: string, signal?: AbortSignal) {
  return orgTreeSchema.parse(await getOrgTree(tenantFromBase(base), { signal }));
}

/**
 * 读取成员编辑选项（含角色列表）。
 * @param base - 当前租户的 API 根路径。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的成员选项数据。
 */
export async function fetchMemberEditOptions(base: string, signal?: AbortSignal) {
  return memberEditOptionsSchema.parse(await getMemberEditOptions(tenantFromBase(base), { signal }));
}

/**
 * 读取指定作用域下保存的高级查询方案。
 * @param base - 当前租户的 API 根路径。
 * @param scope - 查询方案所属作用域。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的查询方案列表。
 */
export async function fetchSavedQueries(base: string, scope: string, signal?: AbortSignal) {
  return savedQueryListSchema.parse(await listSavedQueries(tenantFromBase(base), { scope }, { signal }));
}

/**
 * 分页查询增强成员列表并按契约校验响应。
 * @param base - 当前租户的 API 根路径。
 * @param params - 部门、角色、主管、回收站及分页搜索参数。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的增强成员分页结果。
 */
export async function fetchEnhancedMembers(
  base: string,
  params: ListEnhancedMembersParams,
  signal?: AbortSignal,
) {
  return enhancedMemberPageSchema.parse(await listEnhancedMembers(tenantFromBase(base), params, { signal }));
}

/**
 * 保存新的高级查询方案。
 * @param base - 当前租户的 API 根路径。
 * @param input - 查询方案正文。
 * @returns 创建结果。
 */
export function saveQueryPreset(base: string, input: SavedQueryInput) {
  return createSavedQuery(tenantFromBase(base), input);
}

/**
 * 删除已保存的高级查询方案。
 * @param base - 当前租户的 API 根路径。
 * @param id - 查询方案 ID。
 * @returns 删除完成的 Promise。
 */
export function removeSavedQuery(base: string, id: string) {
  return deleteSavedQuery(tenantFromBase(base), id);
}

/**
 * 更新成员的主管标志。
 * @param base - 当前租户的 API 根路径。
 * @param id - 目标成员 ID。
 * @param isManager - 是否设为主管。
 * @returns 更新完成的 Promise。
 */
export function updateMemberManager(base: string, id: string, isManager: boolean) {
  return setMemberManager(tenantFromBase(base), id, { isManager });
}

/**
 * 以管理员身份代登指定成员。
 * @param base - 当前租户的 API 根路径。
 * @param id - 目标成员 ID。
 * @returns 代登会话响应。
 */
export function impersonateTenantMember(base: string, id: string) {
  return impersonateMember(tenantFromBase(base), id);
}

/**
 * 将成员移入回收站。
 * @param base - 当前租户的 API 根路径。
 * @param id - 目标成员 ID。
 * @returns 操作完成的 Promise。
 */
export function recycleTenantMember(base: string, id: string) {
  return recycleMember(tenantFromBase(base), id);
}

/**
 * 从回收站恢复指定成员。
 * @param base - 当前租户的 API 根路径。
 * @param id - 目标成员 ID。
 * @returns 操作完成的 Promise。
 */
export function restoreTenantMember(base: string, id: string) {
  return restoreMember(tenantFromBase(base), id);
}

/**
 * 彻底删除回收站中的成员记录。
 * @param base - 当前租户的 API 根路径。
 * @param id - 目标成员 ID。
 * @returns 操作完成的 Promise。
 */
export function purgeTenantMember(base: string, id: string) {
  return purgeMember(tenantFromBase(base), id);
}

/**
 * 批量将成员调动至目标部门。
 * @param base - 当前租户的 API 根路径。
 * @param input - 成员 ID 集合及目标部门 ID。
 * @returns 批量更新数量结果。
 */
export function transferTenantMembersDepartment(base: string, input: TransferDepartmentInput) {
  return transferMembersDepartment(tenantFromBase(base), input);
}

/**
 * 配置单个成员的多部门及主部门归属。
 * @param base - 当前租户的 API 根路径。
 * @param id - 目标成员 ID。
 * @param input - 部门 ID 集合与主部门 ID。
 * @returns 操作完成的 Promise。
 */
export function updateMemberDepartments(base: string, id: string, input: MemberDepartmentsInput) {
  return setMemberDepartments(tenantFromBase(base), id, input);
}

/**
 * 管理员重置指定成员密码。
 * @param base - 当前租户的 API 根路径。
 * @param id - 目标成员 ID。
 * @param input - 新密码正文。
 * @returns 操作完成的 Promise。
 */
export function resetMemberPasswordByAdmin(base: string, id: string, input: AdminResetPasswordInput) {
  return adminResetMemberPassword(tenantFromBase(base), id, input);
}

export const roleGroupItemSchema = z.object({
  id: z.string(),
  name: z.string(),
  roleIds: z.array(z.string()),
  sortOrder: z.number().int(),
});
export const roleGroupListSchema = z.object({ items: z.array(roleGroupItemSchema) });
export const memberOptionItemSchema = z.object({
  id: z.string(),
  email: z.string(),
  active: z.boolean(),
  owner: z.boolean(),
});
export const memberOptionListSchema = z.object({ items: z.array(memberOptionItemSchema) });
export const roleMemberItemSchema = z.object({
  id: z.string(),
  email: z.string(),
  departmentName: z.string().nullable(),
  active: z.boolean(),
  owner: z.boolean(),
});
export const roleMemberPageSchema = pageSchema(roleMemberItemSchema);

export type RoleGroupItem = z.infer<typeof roleGroupItemSchema>;
export type MemberOption = z.infer<typeof memberOptionItemSchema>;
export type RoleMemberItem = z.infer<typeof roleMemberItemSchema>;
export type RoleMemberPage = z.infer<typeof roleMemberPageSchema>;

/**
 * 读取租户角色分组列表并校验响应结构。
 * @param base - 当前租户的 API 根路径。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的角色分组列表。
 */
export async function fetchRoleGroups(base: string, signal?: AbortSignal) {
  return roleGroupListSchema.parse(await listRoleGroups(tenantFromBase(base), { signal }));
}

/**
 * 读取租户下全部角色摘要。
 * @param base - 当前租户的 API 根路径。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的角色列表。
 */
export async function fetchAllRoles(base: string, signal?: AbortSignal) {
  return idNameListSchema.parse(await listAllRoles(tenantFromBase(base), { signal }));
}

/**
 * 读取租户下全部可选成员。
 * @param base - 当前租户的 API 根路径。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的成员选项列表。
 */
export async function fetchAllMembers(base: string, signal?: AbortSignal) {
  return memberOptionListSchema.parse(await listAllMembers(tenantFromBase(base), { signal }));
}

/**
 * 分页查询指定角色下的关联成员。
 * @param base - 当前租户的 API 根路径。
 * @param roleId - 目标角色 ID。
 * @param params - 分页参数。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的角色成员分页结果。
 */
export async function fetchRoleMembers(
  base: string,
  roleId: string,
  params: ListRoleMembersParams,
  signal?: AbortSignal,
) {
  return roleMemberPageSchema.parse(await listRoleMembers(tenantFromBase(base), roleId, params, { signal }));
}

/**
 * 创建角色分组。
 * @param base - 当前租户的 API 根路径。
 * @param input - 角色分组创建参数。
 * @returns 新分组 ID 结果。
 */
export function addRoleGroup(base: string, input: RoleGroupInput) {
  return createRoleGroup(tenantFromBase(base), input);
}

/**
 * 删除指定角色分组。
 * @param base - 当前租户的 API 根路径。
 * @param id - 角色分组 ID。
 * @returns 删除完成的 Promise。
 */
export function removeRoleGroup(base: string, id: string) {
  return deleteRoleGroup(tenantFromBase(base), id);
}

/**
 * 将角色分配到指定分组或取消分组。
 * @param base - 当前租户的 API 根路径。
 * @param roleId - 目标角色 ID。
 * @param input - 目标分组 ID（null 表示未分组）。
 * @returns 更新完成的 Promise。
 */
export function setRoleGroupAssignment(base: string, roleId: string, input: AssignRoleGroupInput) {
  return assignRoleGroup(tenantFromBase(base), roleId, input);
}

/**
 * 批量向角色添加成员。
 * @param base - 当前租户的 API 根路径。
 * @param roleId - 目标角色 ID。
 * @param input - 成员 ID 列表。
 * @returns 批量更新结果。
 */
export function addMembersToRole(base: string, roleId: string, input: BatchUsersInput) {
  return batchAddRoleMembers(tenantFromBase(base), roleId, input);
}

/**
 * 批量从角色移除成员。
 * @param base - 当前租户的 API 根路径。
 * @param roleId - 目标角色 ID。
 * @param input - 成员 ID 列表。
 * @returns 批量更新结果。
 */
export function removeMembersFromRole(base: string, roleId: string, input: BatchUsersInput) {
  return batchRemoveRoleMembers(tenantFromBase(base), roleId, input);
}

export function fetchInvitations(base: string, params: ListInvitationsParams, signal?: AbortSignal) {
  return listInvitations(tenantFromBase(base), params, { signal });
}

export function revokeTenantInvitation(base: string, id: string) {
  return revokeInvitation(tenantFromBase(base), id);
}

export function fetchPermissionCatalog(base: string, signal?: AbortSignal) {
  return getPermissionCatalog(tenantFromBase(base), { signal });
}

export function fetchPermissionInspection(base: string, memberId: string, signal?: AbortSignal) {
  return inspectPermissions(tenantFromBase(base), memberId, { signal });
}

export function fetchOrganizationTree(base: string, signal?: AbortSignal) {
  return getOrgTree(tenantFromBase(base), { signal });
}

export function fetchOwnership(base: string, params: GetTenantOwnersParams, signal?: AbortSignal) {
  return getTenantOwners(tenantFromBase(base), params, { signal });
}

export function transferTenantOwnership(base: string, memberId: string) {
  return transferOwnership(tenantFromBase(base), { memberId });
}

export function fetchPositions(base: string, params: ListPositionsParams, signal?: AbortSignal) {
  return listPositions(tenantFromBase(base), params, { signal });
}

export function saveTenantPosition(base: string, id: string, input: SavePositionBody) {
  return savePosition(tenantFromBase(base), id, input);
}

export function removeTenantPosition(base: string, id: string) {
  return deletePosition(tenantFromBase(base), id);
}

export function fetchDirectoryMembers(
  base: string,
  params: ListDirectoryMembersParams,
  signal?: AbortSignal,
) {
  return listDirectoryMembers(tenantFromBase(base), params, { signal });
}

export function fetchPlatformUsers(params: ListPlatformUsersParams, signal?: AbortSignal) {
  return listPlatformUsers(params, { signal });
}

export function fetchTenants(params: ListTenantsParams, signal?: AbortSignal) {
  return listTenants(params, { signal });
}

export function fetchEnabledTenantPackages(signal?: AbortSignal) {
  return listAllTenantPackages({ enabledOnly: true }, { signal });
}

export function fetchTenantLifecycle(tenant: string, signal?: AbortSignal) {
  return getTenantLifecycle(tenant, { signal });
}

export function onboardNewTenant(input: OnboardInput) {
  return onboardTenant(input);
}

export function createDirectTenant(input: NewTenant) {
  return createTenant(input);
}

export function updateTenantPlan(tenant: string, input: PlanInput) {
  return setTenantPlan(tenant, input);
}

export function updateTenantBasic(tenant: string, input: EditTenant) {
  return updateTenant(tenant, input);
}

export function reissueTenantOnboarding(tenant: string) {
  return reissueOnboarding(tenant);
}

export function archiveExistingTenant(tenant: string, confirmation: string) {
  return archiveTenant(tenant, { confirmation });
}

export function restoreExistingTenant(tenant: string, confirmation: string) {
  return restoreTenant(tenant, { confirmation });
}

export async function exportTenantMetadata(tenant: string) {
  saveBlob(await exportTenant(tenant), 'tenant-metadata.json');
}

export function impersonateTenantOwner(tenant: string) {
  return impersonateTenantAdmin(tenant);
}
