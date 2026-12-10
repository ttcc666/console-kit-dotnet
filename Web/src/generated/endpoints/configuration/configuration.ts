/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type {
  ApiLogConfigInput,
  ConfigRollbackInput,
  CreateConfigBody,
  CreateDictionaryBody,
  DeleteMenuNodeParams,
  DeletePlatformMenuNodeParams,
  DeleteTenantMenuTemplateNodeParams,
  DictionaryItemInput,
  DictionaryTypeInput,
  GetLocalizationParams,
  GetMenuTreeParams,
  GetPlatformMenuTreeParams,
  GetTenantLocalizationParams,
  ListApiEndpointsParams,
  ListConfigHistoryParams,
  ListConfigParams,
  ListDictionaryItemsParams,
  ListDictionaryParams,
  ListDictionaryTypesParams,
  ListLocaleOverridesParams,
  ListRegionsParams,
  ListTemplateVersionsParams,
  ListTemplatesParams,
  LocaleInput,
  NodeApisInput,
  OverrideInput,
  PreviewInput,
  PublishTenantMenuTemplateBody,
  RegionUpdateInput,
  ResponseApiEndpointTree,
  ResponseConfigHistoryPage,
  ResponseCountResult,
  ResponseIdResult,
  ResponseIdVersion,
  ResponseLocaleMessages,
  ResponseLocaleOverride,
  ResponseLocaleOverridesPage,
  ResponseLocaleResult,
  ResponseMenuNodeApisResult,
  ResponseMenuNodeContract,
  ResponseMenuTree,
  ResponsePagedDictionaryEntryItem,
  ResponsePagedDictionaryTypeItem,
  ResponsePagedRegionItem,
  ResponsePreferences,
  ResponsePreview,
  ResponseRegionSyncResult,
  ResponseRenderedTemplate,
  ResponseResourcePage,
  ResponseResourceSaved,
  ResponseTemplateItem,
  ResponseTemplatePage,
  ResponseTemplateRevisions,
  SaveMenuNodeBody,
  SavePlatformMenuNodeBody,
  SaveTenantMenuTemplateNodeBody,
  TemplateInput,
  TemplateRollbackInput,
  UpdateConfigBody,
  UpdateDictionaryBody
} from '../../model';

import { orvalRequest } from '../../../shared/api/orval';
import type { BodyType } from '../../../shared/api/orval';


type SecondParameter<T extends (...args: never) => unknown> = Parameters<T>[1];


  export const getLocalization = (
    params?: GetLocalizationParams,
 options?: SecondParameter<typeof orvalRequest<ResponseLocaleMessages>>,) => {
      return orvalRequest<ResponseLocaleMessages>(
      {url: `/api/localization`, method: 'GET',
        params
    },
      options);
    }
  export const listApiEndpoints = (
    params?: ListApiEndpointsParams,
 options?: SecondParameter<typeof orvalRequest<ResponseApiEndpointTree>>,) => {
      return orvalRequest<ResponseApiEndpointTree>(
      {url: `/api/platform/apis`, method: 'GET',
        params
    },
      options);
    }
  export const syncApiEndpoints = (

 options?: SecondParameter<typeof orvalRequest<ResponseCountResult>>,) => {
      return orvalRequest<ResponseCountResult>(
      {url: `/api/platform/apis/sync`, method: 'POST'
    },
      options);
    }
  export const updateApiEndpointLogConfig = (
    id: string,
    apiLogConfigInput: BodyType<ApiLogConfigInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/apis/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: apiLogConfigInput
    },
      options);
    }
  export const getPlatformMenuTree = (
    params?: GetPlatformMenuTreeParams,
 options?: SecondParameter<typeof orvalRequest<ResponseMenuTree>>,) => {
      return orvalRequest<ResponseMenuTree>(
      {url: `/api/platform/menu-tree`, method: 'GET',
        params
    },
      options);
    }
  export const deletePlatformMenuNode = (
    nodeId: string,
    params?: DeletePlatformMenuNodeParams,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/menu-tree/${encodeURIComponent(String(nodeId))}`, method: 'DELETE',
        params
    },
      options);
    }
  export const savePlatformMenuNode = (
    nodeId: string,
    savePlatformMenuNodeBody: BodyType<SavePlatformMenuNodeBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseMenuNodeContract>>,) => {
      return orvalRequest<ResponseMenuNodeContract>(
      {url: `/api/platform/menu-tree/${encodeURIComponent(String(nodeId))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: savePlatformMenuNodeBody
    },
      options);
    }
  export const listRegions = (
    params?: ListRegionsParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedRegionItem>>,) => {
      return orvalRequest<ResponsePagedRegionItem>(
      {url: `/api/platform/regions`, method: 'GET',
        params
    },
      options);
    }
  export const syncRegions = (

 options?: SecondParameter<typeof orvalRequest<ResponseRegionSyncResult>>,) => {
      return orvalRequest<ResponseRegionSyncResult>(
      {url: `/api/platform/regions/sync`, method: 'POST'
    },
      options);
    }
  export const updateRegion = (
    code: string,
    regionUpdateInput: BodyType<RegionUpdateInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/regions/${encodeURIComponent(String(code))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: regionUpdateInput
    },
      options);
    }
  export const getTenantMenuTemplate = (

 options?: SecondParameter<typeof orvalRequest<ResponseMenuTree>>,) => {
      return orvalRequest<ResponseMenuTree>(
      {url: `/api/platform/tenant-menu-template`, method: 'GET'
    },
      options);
    }
  export const previewTenantMenuTemplate = (

 options?: SecondParameter<typeof orvalRequest<ResponsePreview>>,) => {
      return orvalRequest<ResponsePreview>(
      {url: `/api/platform/tenant-menu-template/preview`, method: 'GET'
    },
      options);
    }
  export const publishTenantMenuTemplate = (
    publishTenantMenuTemplateBody: BodyType<PublishTenantMenuTemplateBody>,
 options?: SecondParameter<typeof orvalRequest<ResponsePreview>>,) => {
      return orvalRequest<ResponsePreview>(
      {url: `/api/platform/tenant-menu-template/publish`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: publishTenantMenuTemplateBody
    },
      options);
    }
  export const deleteTenantMenuTemplateNode = (
    nodeId: string,
    params?: DeleteTenantMenuTemplateNodeParams,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/platform/tenant-menu-template/${encodeURIComponent(String(nodeId))}`, method: 'DELETE',
        params
    },
      options);
    }
  export const saveTenantMenuTemplateNode = (
    nodeId: string,
    saveTenantMenuTemplateNodeBody: BodyType<SaveTenantMenuTemplateNodeBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseMenuNodeContract>>,) => {
      return orvalRequest<ResponseMenuNodeContract>(
      {url: `/api/platform/tenant-menu-template/${encodeURIComponent(String(nodeId))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: saveTenantMenuTemplateNodeBody
    },
      options);
    }
  export const getProfileLocale = (

 options?: SecondParameter<typeof orvalRequest<ResponsePreferences>>,) => {
      return orvalRequest<ResponsePreferences>(
      {url: `/api/profile/locale`, method: 'GET'
    },
      options);
    }
  export const setProfileLocale = (
    localeInput: BodyType<LocaleInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseLocaleResult>>,) => {
      return orvalRequest<ResponseLocaleResult>(
      {url: `/api/profile/locale`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: localeInput
    },
      options);
    }
  export const listConfig = (
    tenant: string,
    params?: ListConfigParams,
 options?: SecondParameter<typeof orvalRequest<ResponseResourcePage>>,) => {
      return orvalRequest<ResponseResourcePage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/config`, method: 'GET',
        params
    },
      options);
    }
  export const createConfig = (
    tenant: string,
    createConfigBody: BodyType<CreateConfigBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/config`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: createConfigBody
    },
      options);
    }
  export const updateConfig = (
    tenant: string,
    id: string,
    updateConfigBody: BodyType<UpdateConfigBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/config/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: updateConfigBody
    },
      options);
    }
  export const listConfigHistory = (
    tenant: string,
    id: string,
    params?: ListConfigHistoryParams,
 options?: SecondParameter<typeof orvalRequest<ResponseConfigHistoryPage>>,) => {
      return orvalRequest<ResponseConfigHistoryPage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/config/${encodeURIComponent(String(id))}/history`, method: 'GET',
        params
    },
      options);
    }
  export const rollbackConfig = (
    tenant: string,
    id: string,
    version: number,
    configRollbackInput: BodyType<ConfigRollbackInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdVersion>>,) => {
      return orvalRequest<ResponseIdVersion>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/config/${encodeURIComponent(String(id))}/history/${encodeURIComponent(String(version))}/rollback`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: configRollbackInput
    },
      options);
    }
  export const listDictionary = (
    tenant: string,
    params?: ListDictionaryParams,
 options?: SecondParameter<typeof orvalRequest<ResponseResourcePage>>,) => {
      return orvalRequest<ResponseResourcePage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary`, method: 'GET',
        params
    },
      options);
    }
  export const createDictionary = (
    tenant: string,
    createDictionaryBody: BodyType<CreateDictionaryBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: createDictionaryBody
    },
      options);
    }
  export const listDictionaryItems = (
    tenant: string,
    params?: ListDictionaryItemsParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedDictionaryEntryItem>>,) => {
      return orvalRequest<ResponsePagedDictionaryEntryItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary/items`, method: 'GET',
        params
    },
      options);
    }
  export const createDictionaryItem = (
    tenant: string,
    dictionaryItemInput: BodyType<DictionaryItemInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdResult>>,) => {
      return orvalRequest<ResponseIdResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary/items`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: dictionaryItemInput
    },
      options);
    }
  export const deleteDictionaryItem = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary/items/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const updateDictionaryItem = (
    tenant: string,
    id: string,
    dictionaryItemInput: BodyType<DictionaryItemInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary/items/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: dictionaryItemInput
    },
      options);
    }
  export const listDictionaryTypes = (
    tenant: string,
    params?: ListDictionaryTypesParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedDictionaryTypeItem>>,) => {
      return orvalRequest<ResponsePagedDictionaryTypeItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary/types`, method: 'GET',
        params
    },
      options);
    }
  export const createDictionaryType = (
    tenant: string,
    dictionaryTypeInput: BodyType<DictionaryTypeInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdResult>>,) => {
      return orvalRequest<ResponseIdResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary/types`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: dictionaryTypeInput
    },
      options);
    }
  export const deleteDictionaryType = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary/types/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const updateDictionaryType = (
    tenant: string,
    id: string,
    dictionaryTypeInput: BodyType<DictionaryTypeInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary/types/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: dictionaryTypeInput
    },
      options);
    }
  export const updateDictionary = (
    tenant: string,
    id: string,
    updateDictionaryBody: BodyType<UpdateDictionaryBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseResourceSaved>>,) => {
      return orvalRequest<ResponseResourceSaved>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/dictionary/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: updateDictionaryBody
    },
      options);
    }
  export const getTenantLocalization = (
    tenant: string,
    params?: GetTenantLocalizationParams,
 options?: SecondParameter<typeof orvalRequest<ResponseLocaleMessages>>,) => {
      return orvalRequest<ResponseLocaleMessages>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/localization`, method: 'GET',
        params
    },
      options);
    }
  export const listLocaleOverrides = (
    tenant: string,
    params?: ListLocaleOverridesParams,
 options?: SecondParameter<typeof orvalRequest<ResponseLocaleOverridesPage>>,) => {
      return orvalRequest<ResponseLocaleOverridesPage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/localization/overrides`, method: 'GET',
        params
    },
      options);
    }
  export const saveLocaleOverride = (
    tenant: string,
    overrideInput: BodyType<OverrideInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseLocaleOverride>>,) => {
      return orvalRequest<ResponseLocaleOverride>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/localization/overrides`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: overrideInput
    },
      options);
    }
  export const deleteLocaleOverride = (
    tenant: string,
    locale: string,
    key: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/localization/overrides/${encodeURIComponent(String(locale))}/${encodeURIComponent(String(key))}`, method: 'DELETE'
    },
      options);
    }
  export const getMenuTree = (
    tenant: string,
    params?: GetMenuTreeParams,
 options?: SecondParameter<typeof orvalRequest<ResponseMenuTree>>,) => {
      return orvalRequest<ResponseMenuTree>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/menu-tree`, method: 'GET',
        params
    },
      options);
    }
  export const deleteMenuNode = (
    tenant: string,
    nodeId: string,
    params?: DeleteMenuNodeParams,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/menu-tree/${encodeURIComponent(String(nodeId))}`, method: 'DELETE',
        params
    },
      options);
    }
  export const saveMenuNode = (
    tenant: string,
    nodeId: string,
    saveMenuNodeBody: BodyType<SaveMenuNodeBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseMenuNodeContract>>,) => {
      return orvalRequest<ResponseMenuNodeContract>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/menu-tree/${encodeURIComponent(String(nodeId))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: saveMenuNodeBody
    },
      options);
    }
  export const getMenuNodeApis = (
    tenant: string,
    nodeId: string,
 options?: SecondParameter<typeof orvalRequest<ResponseMenuNodeApisResult>>,) => {
      return orvalRequest<ResponseMenuNodeApisResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/menu-tree/${encodeURIComponent(String(nodeId))}/apis`, method: 'GET'
    },
      options);
    }
  export const setMenuNodeApis = (
    tenant: string,
    nodeId: string,
    nodeApisInput: BodyType<NodeApisInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/menu-tree/${encodeURIComponent(String(nodeId))}/apis`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: nodeApisInput
    },
      options);
    }
  export const listTemplates = (
    tenant: string,
    params?: ListTemplatesParams,
 options?: SecondParameter<typeof orvalRequest<ResponseTemplatePage>>,) => {
      return orvalRequest<ResponseTemplatePage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/templates`, method: 'GET',
        params
    },
      options);
    }
  export const createTemplate = (
    tenant: string,
    templateInput: BodyType<TemplateInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdVersion>>,) => {
      return orvalRequest<ResponseIdVersion>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/templates`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: templateInput
    },
      options);
    }
  export const previewTemplate = (
    tenant: string,
    previewInput: BodyType<PreviewInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseRenderedTemplate>>,) => {
      return orvalRequest<ResponseRenderedTemplate>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/templates/preview`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: previewInput
    },
      options);
    }
  export const getTemplate = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<ResponseTemplateItem>>,) => {
      return orvalRequest<ResponseTemplateItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/templates/${encodeURIComponent(String(id))}`, method: 'GET'
    },
      options);
    }
  export const updateTemplate = (
    tenant: string,
    id: string,
    templateInput: BodyType<TemplateInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdVersion>>,) => {
      return orvalRequest<ResponseIdVersion>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/templates/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: templateInput
    },
      options);
    }
  export const rollbackTemplate = (
    tenant: string,
    id: string,
    templateRollbackInput: BodyType<TemplateRollbackInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdVersion>>,) => {
      return orvalRequest<ResponseIdVersion>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/templates/${encodeURIComponent(String(id))}/rollback`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: templateRollbackInput
    },
      options);
    }
  export const listTemplateVersions = (
    tenant: string,
    id: string,
    params?: ListTemplateVersionsParams,
 options?: SecondParameter<typeof orvalRequest<ResponseTemplateRevisions>>,) => {
      return orvalRequest<ResponseTemplateRevisions>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/templates/${encodeURIComponent(String(id))}/versions`, method: 'GET',
        params
    },
      options);
    }
  export type GetLocalizationResult = NonNullable<Awaited<ReturnType<typeof getLocalization>>>
export type ListApiEndpointsResult = NonNullable<Awaited<ReturnType<typeof listApiEndpoints>>>
export type SyncApiEndpointsResult = NonNullable<Awaited<ReturnType<typeof syncApiEndpoints>>>
export type UpdateApiEndpointLogConfigResult = NonNullable<Awaited<ReturnType<typeof updateApiEndpointLogConfig>>>
export type GetPlatformMenuTreeResult = NonNullable<Awaited<ReturnType<typeof getPlatformMenuTree>>>
export type DeletePlatformMenuNodeResult = NonNullable<Awaited<ReturnType<typeof deletePlatformMenuNode>>>
export type SavePlatformMenuNodeResult = NonNullable<Awaited<ReturnType<typeof savePlatformMenuNode>>>
export type ListRegionsResult = NonNullable<Awaited<ReturnType<typeof listRegions>>>
export type SyncRegionsResult = NonNullable<Awaited<ReturnType<typeof syncRegions>>>
export type UpdateRegionResult = NonNullable<Awaited<ReturnType<typeof updateRegion>>>
export type GetTenantMenuTemplateResult = NonNullable<Awaited<ReturnType<typeof getTenantMenuTemplate>>>
export type PreviewTenantMenuTemplateResult = NonNullable<Awaited<ReturnType<typeof previewTenantMenuTemplate>>>
export type PublishTenantMenuTemplateResult = NonNullable<Awaited<ReturnType<typeof publishTenantMenuTemplate>>>
export type DeleteTenantMenuTemplateNodeResult = NonNullable<Awaited<ReturnType<typeof deleteTenantMenuTemplateNode>>>
export type SaveTenantMenuTemplateNodeResult = NonNullable<Awaited<ReturnType<typeof saveTenantMenuTemplateNode>>>
export type GetProfileLocaleResult = NonNullable<Awaited<ReturnType<typeof getProfileLocale>>>
export type SetProfileLocaleResult = NonNullable<Awaited<ReturnType<typeof setProfileLocale>>>
export type ListConfigResult = NonNullable<Awaited<ReturnType<typeof listConfig>>>
export type CreateConfigResult = NonNullable<Awaited<ReturnType<typeof createConfig>>>
export type UpdateConfigResult = NonNullable<Awaited<ReturnType<typeof updateConfig>>>
export type ListConfigHistoryResult = NonNullable<Awaited<ReturnType<typeof listConfigHistory>>>
export type RollbackConfigResult = NonNullable<Awaited<ReturnType<typeof rollbackConfig>>>
export type ListDictionaryResult = NonNullable<Awaited<ReturnType<typeof listDictionary>>>
export type CreateDictionaryResult = NonNullable<Awaited<ReturnType<typeof createDictionary>>>
export type ListDictionaryItemsResult = NonNullable<Awaited<ReturnType<typeof listDictionaryItems>>>
export type CreateDictionaryItemResult = NonNullable<Awaited<ReturnType<typeof createDictionaryItem>>>
export type DeleteDictionaryItemResult = NonNullable<Awaited<ReturnType<typeof deleteDictionaryItem>>>
export type UpdateDictionaryItemResult = NonNullable<Awaited<ReturnType<typeof updateDictionaryItem>>>
export type ListDictionaryTypesResult = NonNullable<Awaited<ReturnType<typeof listDictionaryTypes>>>
export type CreateDictionaryTypeResult = NonNullable<Awaited<ReturnType<typeof createDictionaryType>>>
export type DeleteDictionaryTypeResult = NonNullable<Awaited<ReturnType<typeof deleteDictionaryType>>>
export type UpdateDictionaryTypeResult = NonNullable<Awaited<ReturnType<typeof updateDictionaryType>>>
export type UpdateDictionaryResult = NonNullable<Awaited<ReturnType<typeof updateDictionary>>>
export type GetTenantLocalizationResult = NonNullable<Awaited<ReturnType<typeof getTenantLocalization>>>
export type ListLocaleOverridesResult = NonNullable<Awaited<ReturnType<typeof listLocaleOverrides>>>
export type SaveLocaleOverrideResult = NonNullable<Awaited<ReturnType<typeof saveLocaleOverride>>>
export type DeleteLocaleOverrideResult = NonNullable<Awaited<ReturnType<typeof deleteLocaleOverride>>>
export type GetMenuTreeResult = NonNullable<Awaited<ReturnType<typeof getMenuTree>>>
export type DeleteMenuNodeResult = NonNullable<Awaited<ReturnType<typeof deleteMenuNode>>>
export type SaveMenuNodeResult = NonNullable<Awaited<ReturnType<typeof saveMenuNode>>>
export type GetMenuNodeApisResult = NonNullable<Awaited<ReturnType<typeof getMenuNodeApis>>>
export type SetMenuNodeApisResult = NonNullable<Awaited<ReturnType<typeof setMenuNodeApis>>>
export type ListTemplatesResult = NonNullable<Awaited<ReturnType<typeof listTemplates>>>
export type CreateTemplateResult = NonNullable<Awaited<ReturnType<typeof createTemplate>>>
export type PreviewTemplateResult = NonNullable<Awaited<ReturnType<typeof previewTemplate>>>
export type GetTemplateResult = NonNullable<Awaited<ReturnType<typeof getTemplate>>>
export type UpdateTemplateResult = NonNullable<Awaited<ReturnType<typeof updateTemplate>>>
export type RollbackTemplateResult = NonNullable<Awaited<ReturnType<typeof rollbackTemplate>>>
export type ListTemplateVersionsResult = NonNullable<Awaited<ReturnType<typeof listTemplateVersions>>>
