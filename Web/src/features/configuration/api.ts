// 定义配置域（菜单发布、接口管理、地区管理、配置历史、字典分类/条目、模板与语言覆盖、菜单树）的请求响应契约。
import {
  createDictionaryItem,
  createDictionaryType,
  createTemplate,
  deleteDictionaryItem,
  deleteDictionaryType,
  deleteLocaleOverride,
  deleteMenuNode,
  deletePlatformMenuNode,
  deleteTenantMenuTemplateNode,
  getMenuTree,
  getPlatformMenuTree,
  getTemplate,
  getTenantMenuTemplate,
  listApiEndpoints,
  listConfigHistory,
  listDictionaryItems,
  listDictionaryTypes,
  listLocaleOverrides,
  listRegions,
  listTemplateVersions,
  listTemplates,
  previewTenantMenuTemplate,
  previewTemplate,
  publishTenantMenuTemplate,
  rollbackConfig,
  rollbackTemplate,
  saveLocaleOverride,
  saveMenuNode,
  savePlatformMenuNode,
  saveTenantMenuTemplateNode,
  syncApiEndpoints,
  syncRegions,
  updateApiEndpointLogConfig,
  updateDictionaryItem,
  updateDictionaryType,
  updateRegion,
  updateTemplate,
} from '@/generated/endpoints/configuration/configuration';
import type {
  ApiLogConfigInput,
  ConfigRollbackInput,
  DictionaryItemInput,
  DictionaryTypeInput,
  ListApiEndpointsParams,
  ListConfigHistoryParams,
  ListDictionaryItemsParams,
  ListDictionaryTypesParams,
  ListLocaleOverridesParams,
  ListRegionsParams,
  ListTemplateVersionsParams,
  ListTemplatesParams,
  OverrideInput,
  PreviewInput,
  PublishTenantMenuTemplateBody,
  RegionUpdateInput,
  SaveMenuNodeBody,
  TemplateInput,
  TemplateRollbackInput,
} from '@/generated/model';
import { pageSchema } from '@/shared/api/contracts';
import { tenantFromBase } from '@/shared/api/operation';
import { z } from 'zod';

export type {
  ApiLogConfigInput,
  ConfigRollbackInput,
  DictionaryItemInput,
  DictionaryTypeInput,
  ListApiEndpointsParams,
  ListConfigHistoryParams,
  ListDictionaryItemsParams,
  ListDictionaryTypesParams,
  ListLocaleOverridesParams,
  ListRegionsParams,
  ListTemplateVersionsParams,
  ListTemplatesParams,
  OverrideInput,
  PreviewInput,
  PublishTenantMenuTemplateBody,
  RegionUpdateInput,
  SaveMenuNodeBody,
  TemplateInput,
  TemplateRollbackInput,
};

export const menuPublicationTenantSchema = z.object({
  tenant: z.string(),
  added: z.number().int(),
  updated: z.number().int(),
  removed: z.number().int(),
  preserved: z.number().int(),
  roles: z.array(z.string()),
  conflicts: z.array(z.string()),
});
export const menuPublicationPreviewSchema = z.object({
  version: z.string(),
  tenants: z.array(menuPublicationTenantSchema),
});
export type MenuPublicationPreview = z.infer<typeof menuPublicationPreviewSchema>;

/**
 * 获取租户默认菜单模板的发布影响预览并校验响应。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的发布预览结果。
 */
export async function fetchMenuTemplatePreview(signal?: AbortSignal) {
  return menuPublicationPreviewSchema.parse(await previewTenantMenuTemplate({ signal }));
}

/**
 * 发布租户默认菜单模板，提交预览版本号以防止并发覆盖。
 * @param input - 含预览版本号的发布请求体。
 * @returns 校验后的发布结果预览。
 */
export async function publishMenuTemplate(input: PublishTenantMenuTemplateBody) {
  return menuPublicationPreviewSchema.parse(await publishTenantMenuTemplate(input));
}

export const apiEndpointItemSchema = z.object({
  id: z.string(),
  groupName: z.string(),
  method: z.string(),
  route: z.string(),
  operationId: z.string().nullable(),
  summary: z.string().nullable(),
  logEnabled: z.boolean(),
  logRequest: z.boolean(),
  logResponse: z.boolean(),
  syncedAt: z.number(),
});
export const apiEndpointGroupSchema = z.object({
  groupName: z.string(),
  items: z.array(apiEndpointItemSchema),
});
export const apiEndpointTreeSchema = z.object({
  groups: z.array(apiEndpointGroupSchema),
  items: z.array(apiEndpointItemSchema),
});
export const apiSyncResultSchema = z.object({
  updated: z.number().int(),
});

export type ApiEndpointItem = z.infer<typeof apiEndpointItemSchema>;
export type ApiEndpointGroup = z.infer<typeof apiEndpointGroupSchema>;
export type ApiEndpointTree = z.infer<typeof apiEndpointTreeSchema>;
export type ApiSyncResult = z.infer<typeof apiSyncResultSchema>;

/**
 * 读取平台接口分组树并按契约校验。
 * @param params - 搜索过滤参数。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的接口分组树。
 */
export async function fetchApiEndpoints(params: ListApiEndpointsParams, signal?: AbortSignal) {
  return apiEndpointTreeSchema.parse(await listApiEndpoints(params, { signal }));
}

/**
 * 从后端路由表同步平台接口并校验同步计数结果。
 * @returns 含同步更新接口数的结果。
 */
export async function syncBackendApiEndpoints() {
  return apiSyncResultSchema.parse(await syncApiEndpoints());
}

/**
 * 更新指定接口的操作日志及请求/响应记录配置。
 * @param id - 接口记录 ID。
 * @param input - 日志开关配置。
 * @returns 更新完成的 Promise。
 */
export function saveApiEndpointLogConfig(id: string, input: ApiLogConfigInput) {
  return updateApiEndpointLogConfig(id, input);
}

export const regionItemSchema = z.object({
  code: z.string(),
  name: z.string(),
  level: z.number().int(),
  parentCode: z.string().nullable(),
  hot: z.boolean(),
  enabled: z.boolean(),
  sortOrder: z.number().int(),
});
export const regionPageSchema = pageSchema(regionItemSchema);
export const regionSyncResultSchema = z.object({
  synced: z.number().int(),
  source: z.string(),
});

export type RegionItem = z.infer<typeof regionItemSchema>;
export type RegionPage = z.infer<typeof regionPageSchema>;
export type RegionSyncResult = z.infer<typeof regionSyncResultSchema>;

/**
 * 分页查询全国行政区划地区列表并按契约校验。
 * @param params - 层级、热门、上级代码与分页搜索参数。
 * @param signal - 可选的请求取消信号。
 * @returns 校验后的地区分页结果。
 */
export async function fetchRegions(params: ListRegionsParams, signal?: AbortSignal) {
  return regionPageSchema.parse(await listRegions(params, { signal }));
}

/**
 * 更新指定地区的启用或热门状态。
 * @param code - 行政区划代码。
 * @param input - 地区状态局部更新正文。
 * @returns 更新完成的 Promise。
 */
export function patchRegion(code: string, input: RegionUpdateInput) {
  return updateRegion(code, input);
}

/**
 * 同步全国行政区划基础数据并校验同步结果。
 * @returns 含同步条数及来源的结果。
 */
export async function syncAllRegions() {
  return regionSyncResultSchema.parse(await syncRegions());
}

export const idVersionSchema = z.object({
  id: z.string(),
  version: z.number().int(),
});
export type IdVersion = z.infer<typeof idVersionSchema>;

export const configHistoryItemSchema = z.object({
  version: z.number().int(),
  action: z.string(),
  key: z.string(),
  value: z.string(),
  actor: z.string().nullable(),
  at: z.number().nullable(),
  sourceVersion: z.number().int().nullable(),
});
export const configHistoryPageSchema = pageSchema(configHistoryItemSchema).extend({
  currentVersion: z.number().int(),
});

export type ConfigHistoryItem = z.infer<typeof configHistoryItemSchema>;
export type ConfigHistoryPage = z.infer<typeof configHistoryPageSchema>;

/**
 * 分页读取指定系统配置的版本变更历史。
 * @param base - 当前租户 API 根路径。
 * @param id - 配置项 ID。
 * @param params - 分页和搜索参数。
 * @param signal - 可选取消信号。
 * @returns 校验后的配置版本分页结果。
 */
export async function fetchConfigHistory(
  base: string,
  id: string,
  params: ListConfigHistoryParams,
  signal?: AbortSignal,
) {
  return configHistoryPageSchema.parse(await listConfigHistory(tenantFromBase(base), id, params, { signal }));
}

/**
 * 将系统配置回滚到指定历史版本并校验生成的新版本号。
 * @param base - 当前租户 API 根路径。
 * @param id - 配置项 ID。
 * @param version - 目标历史版本号。
 * @param input - 乐观并发检查用的期望当前版本。
 * @returns 新生成版本号结果。
 */
export async function rollbackConfigVersion(
  base: string,
  id: string,
  version: number,
  input: ConfigRollbackInput,
) {
  return idVersionSchema.parse(await rollbackConfig(tenantFromBase(base), id, version, input));
}

export const dictionaryTypeItemSchema = z.object({
  id: z.string(),
  code: z.string(),
  name: z.string(),
  description: z.string().nullable(),
  sortOrder: z.number().int(),
  active: z.boolean(),
});
export const dictionaryTypePageSchema = pageSchema(dictionaryTypeItemSchema);
export const dictionaryEntryItemSchema = z.object({
  id: z.string(),
  typeId: z.string(),
  code: z.string(),
  label: z.string(),
  value: z.string().nullable(),
  sortOrder: z.number().int(),
  active: z.boolean(),
});
export const dictionaryEntryPageSchema = pageSchema(dictionaryEntryItemSchema);

export type DictionaryTypeItem = z.infer<typeof dictionaryTypeItemSchema>;
export type DictionaryTypePage = z.infer<typeof dictionaryTypePageSchema>;
export type DictionaryEntryItem = z.infer<typeof dictionaryEntryItemSchema>;
export type DictionaryEntryPage = z.infer<typeof dictionaryEntryPageSchema>;

/**
 * 分页读取租户数据字典大类。
 */
export async function fetchDictionaryTypes(
  base: string,
  params: ListDictionaryTypesParams,
  signal?: AbortSignal,
) {
  return dictionaryTypePageSchema.parse(await listDictionaryTypes(tenantFromBase(base), params, { signal }));
}

/**
 * 创建数据字典大类。
 */
export function createTenantDictionaryType(base: string, input: DictionaryTypeInput) {
  return createDictionaryType(tenantFromBase(base), input);
}

/**
 * 更新指定数据字典大类。
 */
export function updateTenantDictionaryType(base: string, id: string, input: DictionaryTypeInput) {
  return updateDictionaryType(tenantFromBase(base), id, input);
}

/**
 * 删除指定数据字典大类。
 */
export function removeTenantDictionaryType(base: string, id: string) {
  return deleteDictionaryType(tenantFromBase(base), id);
}

/**
 * 分页读取租户数据字典小类条目。
 */
export async function fetchDictionaryItems(
  base: string,
  params: ListDictionaryItemsParams,
  signal?: AbortSignal,
) {
  return dictionaryEntryPageSchema.parse(await listDictionaryItems(tenantFromBase(base), params, { signal }));
}

/**
 * 创建数据字典小类条目。
 */
export function createTenantDictionaryItem(base: string, input: DictionaryItemInput) {
  return createDictionaryItem(tenantFromBase(base), input);
}

/**
 * 更新指定数据字典小类条目。
 */
export function updateTenantDictionaryItem(base: string, id: string, input: DictionaryItemInput) {
  return updateDictionaryItem(tenantFromBase(base), id, input);
}

/**
 * 删除指定数据字典小类条目。
 */
export function removeTenantDictionaryItem(base: string, id: string) {
  return deleteDictionaryItem(tenantFromBase(base), id);
}

export const templateItemSchema = z.object({
  id: z.string(),
  key: z.string(),
  name: z.string(),
  channel: z.string(),
  subject: z.string(),
  body: z.string(),
  version: z.number().int(),
  at: z.number(),
});
export const templatePageSchema = pageSchema(templateItemSchema).extend({
  canWrite: z.boolean(),
});
export const templateRevisionItemSchema = templateItemSchema.extend({
  actor: z.string().nullable(),
});
export const templateRevisionsSchema = pageSchema(templateRevisionItemSchema).extend({
  canWrite: z.boolean(),
  currentVersion: z.number().int(),
});
export const renderedTemplateSchema = z.object({
  channel: z.string(),
  contentType: z.string(),
  subject: z.string(),
  body: z.string(),
  missing: z.array(z.string()),
});

export type TemplateItem = z.infer<typeof templateItemSchema>;
export type TemplatePage = z.infer<typeof templatePageSchema>;
export type TemplateRevisionItem = z.infer<typeof templateRevisionItemSchema>;
export type TemplateRevisions = z.infer<typeof templateRevisionsSchema>;
export type RenderedTemplate = z.infer<typeof renderedTemplateSchema>;

/**
 * 分页查询租户内容模板列表。
 */
export async function fetchTemplates(base: string, params: ListTemplatesParams, signal?: AbortSignal) {
  return templatePageSchema.parse(await listTemplates(tenantFromBase(base), params, { signal }));
}

/**
 * 读取指定内容模板详情。
 */
export async function fetchTemplateDetail(base: string, id: string, signal?: AbortSignal) {
  return templateItemSchema.parse(await getTemplate(tenantFromBase(base), id, { signal }));
}

/**
 * 创建新内容模板并校验返回版本号。
 */
export async function createContentTemplate(base: string, input: TemplateInput) {
  return idVersionSchema.parse(await createTemplate(tenantFromBase(base), input));
}

/**
 * 更新现有内容模板并校验返回版本号。
 */
export async function updateContentTemplate(base: string, id: string, input: TemplateInput) {
  return idVersionSchema.parse(await updateTemplate(tenantFromBase(base), id, input));
}

/**
 * 渲染内容模板预览结果（不触发发送或持久化）。
 */
export async function renderTemplatePreview(base: string, input: PreviewInput) {
  return renderedTemplateSchema.parse(await previewTemplate(tenantFromBase(base), input));
}

/**
 * 分页查询指定内容模板的历史版本列表。
 */
export async function fetchTemplateVersions(
  base: string,
  id: string,
  params: ListTemplateVersionsParams,
  signal?: AbortSignal,
) {
  return templateRevisionsSchema.parse(
    await listTemplateVersions(tenantFromBase(base), id, params, { signal }),
  );
}

/**
 * 回滚内容模板到历史版本并校验生成的新版本号。
 */
export async function rollbackContentTemplate(base: string, id: string, input: TemplateRollbackInput) {
  return idVersionSchema.parse(await rollbackTemplate(tenantFromBase(base), id, input));
}

export const localeOverrideItemSchema = z.object({
  id: z.string(),
  locale: z.string(),
  key: z.string(),
  value: z.string(),
});
export const localeChoiceSchema = z.object({
  key: z.string(),
  label: z.string(),
});
export const localeOverridesPageSchema = pageSchema(localeOverrideItemSchema).extend({
  canWrite: z.boolean(),
  locale: z.string(),
  locales: z.array(localeChoiceSchema),
  messages: z.record(z.string(), z.string()),
});

export type LocaleOverrideItem = z.infer<typeof localeOverrideItemSchema>;
export type LocaleOverridesPage = z.infer<typeof localeOverridesPageSchema>;

/**
 * 分页读取租户本地化词条覆盖。
 */
export async function fetchLocaleOverrides(
  base: string,
  params: ListLocaleOverridesParams,
  signal?: AbortSignal,
) {
  return localeOverridesPageSchema.parse(await listLocaleOverrides(tenantFromBase(base), params, { signal }));
}

/**
 * 保存租户指定语言的词条覆盖。
 */
export function saveTenantLocaleOverride(base: string, input: OverrideInput) {
  return saveLocaleOverride(tenantFromBase(base), input);
}

/**
 * 移除指定语言的词条覆盖，恢复默认界面文本。
 */
export function removeTenantLocaleOverride(base: string, locale: string, key: string) {
  return deleteLocaleOverride(tenantFromBase(base), locale, key);
}

export const menuRouteActionSchema = z.object({
  key: z.string(),
  label: z.string(),
  grantable: z.boolean(),
  operationIds: z.array(z.string()),
});
export const menuRouteOptionSchema = z.object({
  key: z.string(),
  label: z.string(),
  grantable: z.boolean(),
  actions: z.array(menuRouteActionSchema),
});
export const menuRoleOptionSchema = z.object({
  key: z.string(),
  label: z.string(),
});
export const menuTreeItemSchema = z.object({
  id: z.string(),
  kind: z.string(),
  label: z.string(),
  labelKey: z.string().nullable().optional(),
  labels: z.record(z.string(), z.string()).nullable().optional(),
  parentId: z.string().nullable(),
  routeKey: z.string().nullable(),
  routePath: z.string().nullable().optional(),
  componentKey: z.string().nullable().optional(),
  actionKey: z.string().nullable().optional(),
  permission: z.string().nullable(),
  icon: z.string().nullable().optional(),
  order: z.number().int(),
  visible: z.boolean(),
  enabled: z.boolean().optional(),
  version: z.number().int().optional(),
  roleIds: z.array(z.string()).nullable().optional(),
});
export const menuTreeResponseSchema = z.object({
  items: z.array(menuTreeItemSchema),
  routes: z.array(menuRouteOptionSchema),
  roles: z.array(menuRoleOptionSchema),
  permissions: z.array(z.string()),
  manifestVersion: z.string(),
  operationIds: z.array(z.string()),
  legacyOperationIds: z.array(z.string()),
});

export type MenuRouteAction = z.infer<typeof menuRouteActionSchema>;
export type MenuRouteOption = z.infer<typeof menuRouteOptionSchema>;
export type MenuRoleOption = z.infer<typeof menuRoleOptionSchema>;
export type MenuTreeItem = z.infer<typeof menuTreeItemSchema>;
export type MenuTreeResponse = z.infer<typeof menuTreeResponseSchema>;

/**
 * 按平台、模板或租户作用域读取可管理菜单树并校验契约。
 */
export async function fetchMenuTree(
  base: string,
  template = false,
  signal?: AbortSignal,
): Promise<MenuTreeResponse> {
  if (template) return menuTreeResponseSchema.parse(await getTenantMenuTemplate({ signal }));
  if (base === '/api/platform') {
    return menuTreeResponseSchema.parse(await getPlatformMenuTree({ manage: true }, { signal }));
  }
  return menuTreeResponseSchema.parse(await getMenuTree(tenantFromBase(base), { manage: true }, { signal }));
}

/**
 * 按作用域保存菜单树节点。
 */
export function saveMenuTreeNode(base: string, template: boolean, nodeId: string, input: SaveMenuNodeBody) {
  if (template) return saveTenantMenuTemplateNode(nodeId, input);
  if (base === '/api/platform') return savePlatformMenuNode(nodeId, input);
  return saveMenuNode(tenantFromBase(base), nodeId, input);
}

/**
 * 按作用域删除指定版本的菜单树节点。
 */
export function removeMenuTreeNode(
  base: string,
  template: boolean,
  nodeId: string,
  expectedVersion?: number,
) {
  if (template) return deleteTenantMenuTemplateNode(nodeId, { expectedVersion });
  if (base === '/api/platform') return deletePlatformMenuNode(nodeId, { expectedVersion });
  return deleteMenuNode(tenantFromBase(base), nodeId, { expectedVersion });
}
