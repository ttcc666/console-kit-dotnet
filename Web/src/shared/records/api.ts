// 校验通用记录列表与编辑选项，并将响应转换为表单草稿。
import { z } from 'zod';
import { pageSchema, type PageParams } from '@/shared/api/contracts';
import { ApiError } from '@/shared/api/client';
import { translateApiError } from '@/shared/i18n';
import {
  createConfig,
  createDictionary,
  listConfig,
  listDictionary,
  updateConfig,
  updateDictionary,
} from '@/generated/endpoints/configuration/configuration';
import { createJobs, listInbox, listJobs, updateJobs } from '@/generated/endpoints/operations/operations';
import {
  createDepartments,
  createRoles,
  getMemberEditOptions,
  listDepartments,
  listMembers,
  listRoles,
  updateDepartments,
  updateMembers,
  updateRoles,
} from '@/generated/endpoints/tenancy/tenancy';
import { operationPath, tenantFromBase } from '@/shared/api/operation';

const recordRowSchema = z.looseObject({
  id: z.string(),
  name: z.string(),
  editVersion: z.number().int().optional(),
  owner: z.boolean().optional(),
});
const optionSchema = z.object({ id: z.string(), name: z.string() });
export const recordOptionsSchema = z.object({
  menuNodes: z
    .array(
      optionSchema.extend({
        parentId: z.string().nullable(),
        kind: z.string(),
        enabled: z.boolean(),
        labelKey: z.string().nullable().optional(),
        labels: z.record(z.string(), z.string()).nullable().optional(),
        menuName: z.string().nullable().optional(),
        menuLabelKey: z.string().nullable().optional(),
        menuLabels: z.record(z.string(), z.string()).nullable().optional(),
      }),
    )
    .optional(),
  positions: z.array(optionSchema.extend({ active: z.union([z.literal(0), z.literal(1)]) })).optional(),
  departments: z.array(optionSchema).optional(),
  roles: z.array(optionSchema).optional(),
  taskTypes: z.array(z.string()).optional(),
  scheduleModes: z.array(z.string()).optional(),
  misfirePolicies: z.array(z.string()).optional(),
  timeZones: z.array(z.string()).optional(),
  recipients: z.array(optionSchema).optional(),
});
const facetOptions = z.array(z.object({ id: z.string(), label: z.string(), count: z.number().int() }));
export const recordPageSchema = pageSchema(recordRowSchema).extend({
  options: recordOptionsSchema.optional(),
  facets: z.object({ status: facetOptions, roles: facetOptions }).optional(),
});
export type RecordDataMap = Record<string, unknown>;
export type RecordRow = z.infer<typeof recordRowSchema> & RecordDataMap;
export type RecordOptions = NonNullable<z.infer<typeof recordPageSchema>['options']>;
export type RecordPageData = z.infer<typeof recordPageSchema>;
export type RecordDraft = RecordDataMap & { id: string; editVersion?: number; stale?: boolean };
export type RecordQuery = PageParams & { status?: string; roles?: string; sort?: string };

const operations = {
  members: {
    list: 'listMembers',
    load: listMembers,
    update: updateMembers,
    editOptions: getMemberEditOptions,
  },
  roles: { list: 'listRoles', load: listRoles, create: createRoles, update: updateRoles },
  departments: {
    list: 'listDepartments',
    load: listDepartments,
    create: createDepartments,
    update: updateDepartments,
  },
  dictionary: {
    list: 'listDictionary',
    load: listDictionary,
    create: createDictionary,
    update: updateDictionary,
  },
  config: { list: 'listConfig', load: listConfig, create: createConfig, update: updateConfig },
  jobs: { list: 'listJobs', load: listJobs, create: createJobs, update: updateJobs },
  inbox: { list: 'listInbox', load: listInbox },
} as const;

export function recordListPath(base: string, key: string, query: RecordQuery) {
  const operation = operations[key as keyof typeof operations]?.list;
  if (!operation) throw new ApiError(translateApiError('record_list_not_found', 0), 0);
  return operationPath(operation, { tenant: tenantFromBase(base) }, query);
}

export async function fetchRecordPage(
  base: string,
  key: string,
  query: RecordQuery,
  signal?: AbortSignal,
): Promise<RecordPageData> {
  const entry = operations[key as keyof typeof operations];
  if (!entry) throw new ApiError(translateApiError('record_list_not_found', 0), 0);
  return recordPageSchema.parse(await entry.load(tenantFromBase(base), query, { signal }));
}

export function recordEditOptionsPath(base: string, key: string) {
  const entry = operations[key as keyof typeof operations];
  if (!entry || !('editOptions' in entry)) return null;
  return operationPath('getMemberEditOptions', { tenant: tenantFromBase(base) });
}

export async function fetchRecordEditOptions(
  base: string,
  key: string,
  signal?: AbortSignal,
): Promise<RecordOptions> {
  const entry = operations[key as keyof typeof operations];
  if (!entry || !('editOptions' in entry))
    throw new ApiError(translateApiError('record_edit_options_unsupported', 0), 0);
  return recordOptionsSchema.parse(await entry.editOptions(tenantFromBase(base), { signal }));
}

export function saveRecord(base: string, key: string, editor: RecordDraft) {
  const draftSchema = z.looseObject({
    id: z.string().min(1),
    name: z.string().trim().min(1, translateApiError('record_name_required', 400)),
    editVersion: z.number().int().nonnegative().optional(),
  });
  const checked = draftSchema.safeParse(editor);
  if (!checked.success) {
    const problem = z.flattenError(checked.error);
    const errors: Record<string, string[]> = Object.fromEntries(
      Object.entries(problem.fieldErrors).flatMap(([field, value]) => (value ? [[field, value]] : [])),
    );
    throw new ApiError(checked.error.issues[0]?.message ?? translateApiError('invalid_form', 400), 400, {
      code: 'invalid_form',
      errors,
    });
  }
  const { id, editVersion, stale: _, ...payload } = checked.data;
  const tenant = tenantFromBase(base);
  const ops = operations[key as keyof typeof operations];
  if (id === 'new') {
    const create = ops && 'create' in ops && ops.create;
    if (!create) throw new ApiError(translateApiError('record_create_unsupported', 0), 0);
    return create(tenant, payload);
  }
  const update = ops && 'update' in ops && ops.update;
  if (editVersion == null)
    throw new ApiError(translateApiError('edit_version_required', 428), 428, {
      code: 'edit_version_required',
    });
  if (!update) throw new ApiError(translateApiError('record_update_unsupported', 0), 0);
  return update(tenant, id, { ...payload, editVersion });
}

export const onOff = (value: unknown) => (value ? '启用' : '停用');
export const showTime = (value: unknown, locale = document.documentElement.lang || 'zh-CN') =>
  value
    ? new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short' }).format(
        new Date(Number(value) * 1000),
      )
    : '—';
export const splitIds = (value: unknown): string[] =>
  Array.isArray(value) ? value.filter((item): item is string => typeof item === 'string') : [];
export const readGrants = splitIds;

export function readData(row?: RecordDataMap | null): RecordDataMap {
  const data = row?.data;
  return data && typeof data === 'object' && !Array.isArray(data) ? (data as RecordDataMap) : {};
}
