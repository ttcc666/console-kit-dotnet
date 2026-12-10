// 定义文件存储与批量导入导出的请求响应契约并集中校验服务端返回值。
import {
  cancelTransfer,
  commitTransfer,
  createFileShareLink,
  deleteFile,
  downloadDictionaryReport,
  downloadFile,
  downloadTransferErrors,
  exportTransfer,
  getTransferBatch,
  listFiles,
  listTransfers,
  previewTransfer,
  uploadFile,
} from '@/generated/endpoints/files/files';
import type { ListFilesParams, ListTransfersParams } from '@/generated/model';
import { saveBlob } from '@/shared/api/client';
import { pageSchema } from '@/shared/api/contracts';
import { tenantFromBase } from '@/shared/api/operation';
import { z } from 'zod';

export type { ListFilesParams, ListTransfersParams };

export const fileItemSchema = z.object({
  id: z.string(),
  name: z.string(),
  provider: z.string(),
  size: z.number(),
  createdAt: z.number(),
  canDelete: z.boolean(),
  isImage: z.boolean().optional(),
  protectedUrl: z.string().optional(),
});

export const fileInventorySchema = pageSchema(fileItemSchema).extend({
  providers: z.array(z.string()),
  defaultProvider: z.string(),
  maxFileBytes: z.number(),
  quotaBytes: z.number(),
  usageBytes: z.number(),
  usageIsScoped: z.boolean(),
  editable: z.boolean(),
  canUpload: z.boolean(),
});

export const fileShareLinkSchema = z.object({
  url: z.string(),
  protectedUrl: z.string(),
  expiresAt: z.number(),
});

export const transferErrorSchema = z.object({
  row: z.number().int(),
  error: z.string(),
});

export const transferItemSchema = z.object({
  id: z.string(),
  provider: z.string(),
  filename: z.string(),
  status: z.string(),
  rows: z.number().int(),
  create: z.number().int(),
  update: z.number().int(),
  errorCount: z.number().int(),
  errors: z.array(transferErrorSchema),
  at: z.number(),
  updatedAt: z.number().nullable(),
  expiresAt: z.number(),
});

export const transferProviderSchema = z.object({
  key: z.string(),
  label: z.string(),
  columns: z.array(z.string()),
  canImport: z.boolean(),
});

export const transferPageSchema = pageSchema(transferItemSchema).extend({
  providers: z.array(transferProviderSchema),
  maxFileBytes: z.number(),
  maxRows: z.number().int(),
});

export type FileItem = z.infer<typeof fileItemSchema>;
export type FileInventory = z.infer<typeof fileInventorySchema>;
export type TransferError = z.infer<typeof transferErrorSchema>;
export type TransferItem = z.infer<typeof transferItemSchema>;
export type TransferProvider = z.infer<typeof transferProviderSchema>;
export type TransferPage = z.infer<typeof transferPageSchema>;

export async function fetchFileInventory(base: string, params: ListFilesParams, signal?: AbortSignal) {
  return fileInventorySchema.parse(await listFiles(tenantFromBase(base), params, { signal }));
}

export function uploadTenantFile(base: string, file: File, provider?: string) {
  return uploadFile(tenantFromBase(base), { file, provider: provider || undefined });
}

export function removeTenantFile(base: string, id: string) {
  return deleteFile(tenantFromBase(base), id);
}

export async function issueFileShareLink(base: string, id: string, minutes = 15) {
  return fileShareLinkSchema.parse(await createFileShareLink(tenantFromBase(base), id, { minutes }));
}

export async function downloadTenantFile(base: string, id: string, filename: string) {
  saveBlob(await downloadFile(tenantFromBase(base), id), filename);
}

export async function downloadTenantDictionaryPdf(base: string) {
  saveBlob(await downloadDictionaryReport(tenantFromBase(base)), 'dictionary.pdf');
}

export async function fetchTransferBatches(base: string, params: ListTransfersParams, signal?: AbortSignal) {
  return transferPageSchema.parse(await listTransfers(tenantFromBase(base), params, { signal }));
}

export async function fetchTransferBatchDetail(base: string, id: string, signal?: AbortSignal) {
  return transferItemSchema.parse(await getTransferBatch(tenantFromBase(base), id, { signal }));
}

export async function previewTransferUpload(
  base: string,
  provider: string,
  file: File,
  replace: boolean,
  literalQuotes?: string,
) {
  return transferItemSchema.parse(
    await previewTransfer(
      tenantFromBase(base),
      provider,
      { file, literalQuotes: literalQuotes || undefined },
      { replace },
    ),
  );
}

export function commitTransferBatch(base: string, id: string) {
  return commitTransfer(tenantFromBase(base), id);
}

export function cancelTransferBatch(base: string, id: string) {
  return cancelTransfer(tenantFromBase(base), id);
}

export async function downloadTransferSpreadsheet(base: string, provider: string, format: 'csv' | 'xlsx') {
  saveBlob(await exportTransfer(tenantFromBase(base), provider, format), `${provider}.${format}`);
}

export async function downloadTransferBatchErrors(base: string, id: string) {
  saveBlob(await downloadTransferErrors(tenantFromBase(base), id), 'import-errors.csv');
}
