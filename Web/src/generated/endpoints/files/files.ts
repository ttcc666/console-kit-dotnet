/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type {
  DownloadFileParams,
  DownloadSharedFileParams,
  FileShareInput,
  ListFilesParams,
  ListTransfersParams,
  PreviewTransferBody,
  PreviewTransferParams,
  ResponseFileInventory,
  ResponseFileShareLink,
  ResponseTransferItem,
  ResponseTransferPage,
  ResponseUploadedFile,
  UploadFileBody
} from '../../model';

import { orvalRequest } from '../../../shared/api/orval';
import type { BodyType } from '../../../shared/api/orval';


type SecondParameter<T extends (...args: never) => unknown> = Parameters<T>[1];


  export const downloadSharedFile = (
    token: string,
    params?: DownloadSharedFileParams,
 options?: SecondParameter<typeof orvalRequest<Blob>>,) => {
      return orvalRequest<Blob>(
      {url: `/api/files/shared/${encodeURIComponent(String(token))}`, method: 'GET',
        params,
        responseType: 'blob'
    },
      options);
    }
  export const listFiles = (
    tenant: string,
    params?: ListFilesParams,
 options?: SecondParameter<typeof orvalRequest<ResponseFileInventory>>,) => {
      return orvalRequest<ResponseFileInventory>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/files`, method: 'GET',
        params
    },
      options);
    }
  export const uploadFile = (
    tenant: string,
    uploadFileBody: BodyType<UploadFileBody>,
 options?: SecondParameter<typeof orvalRequest<ResponseUploadedFile>>,) => {const formData = new FormData();
formData.append(`file`, uploadFileBody.file);
if(uploadFileBody.provider !== undefined) {
 formData.append(`provider`, uploadFileBody.provider);
 }

      return orvalRequest<ResponseUploadedFile>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/files`, method: 'POST',
      headers: {'Content-Type': 'multipart/form-data', },
       data: formData
    },
      options);
    }
  export const deleteFile = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/files/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const downloadFile = (
    tenant: string,
    id: string,
    params?: DownloadFileParams,
 options?: SecondParameter<typeof orvalRequest<Blob>>,) => {
      return orvalRequest<Blob>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/files/${encodeURIComponent(String(id))}/download`, method: 'GET',
        params,
        responseType: 'blob'
    },
      options);
    }
  export const createFileShareLink = (
    tenant: string,
    id: string,
    nullFileShareInput?: BodyType<null | FileShareInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseFileShareLink>>,) => {
      return orvalRequest<ResponseFileShareLink>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/files/${encodeURIComponent(String(id))}/share-link`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: nullFileShareInput
    },
      options);
    }
  export const downloadDictionaryReport = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<Blob>>,) => {
      return orvalRequest<Blob>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/reports/dictionary.pdf`, method: 'GET',
        responseType: 'blob'
    },
      options);
    }
  export const listTransfers = (
    tenant: string,
    params?: ListTransfersParams,
 options?: SecondParameter<typeof orvalRequest<ResponseTransferPage>>,) => {
      return orvalRequest<ResponseTransferPage>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/transfers`, method: 'GET',
        params
    },
      options);
    }
  export const getTransferBatch = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<ResponseTransferItem>>,) => {
      return orvalRequest<ResponseTransferItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/transfers/batches/${encodeURIComponent(String(id))}`, method: 'GET'
    },
      options);
    }
  export const cancelTransfer = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<ResponseTransferItem>>,) => {
      return orvalRequest<ResponseTransferItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/transfers/batches/${encodeURIComponent(String(id))}/cancel`, method: 'POST'
    },
      options);
    }
  export const commitTransfer = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<ResponseTransferItem>>,) => {
      return orvalRequest<ResponseTransferItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/transfers/batches/${encodeURIComponent(String(id))}/commit`, method: 'POST'
    },
      options);
    }
  export const downloadTransferErrors = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<Blob>>,) => {
      return orvalRequest<Blob>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/transfers/batches/${encodeURIComponent(String(id))}/errors.csv`, method: 'GET',
        responseType: 'blob'
    },
      options);
    }
  export const exportTransfer = (
    tenant: string,
    provider: string,
    format: string,
 options?: SecondParameter<typeof orvalRequest<Blob>>,) => {
      return orvalRequest<Blob>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/transfers/${encodeURIComponent(String(provider))}/export/${encodeURIComponent(String(format))}`, method: 'GET',
        responseType: 'blob'
    },
      options);
    }
  export const previewTransfer = (
    tenant: string,
    provider: string,
    previewTransferBody: BodyType<PreviewTransferBody>,
    params?: PreviewTransferParams,
 options?: SecondParameter<typeof orvalRequest<ResponseTransferItem>>,) => {const formData = new FormData();
formData.append(`file`, previewTransferBody.file);
if(previewTransferBody.literalQuotes !== undefined) {
 formData.append(`literalQuotes`, previewTransferBody.literalQuotes);
 }

      return orvalRequest<ResponseTransferItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/transfers/${encodeURIComponent(String(provider))}/preview`, method: 'POST',
      headers: {'Content-Type': 'multipart/form-data', },
       data: formData,
        params
    },
      options);
    }
  export type DownloadSharedFileResult = NonNullable<Awaited<ReturnType<typeof downloadSharedFile>>>
export type ListFilesResult = NonNullable<Awaited<ReturnType<typeof listFiles>>>
export type UploadFileResult = NonNullable<Awaited<ReturnType<typeof uploadFile>>>
export type DeleteFileResult = NonNullable<Awaited<ReturnType<typeof deleteFile>>>
export type DownloadFileResult = NonNullable<Awaited<ReturnType<typeof downloadFile>>>
export type CreateFileShareLinkResult = NonNullable<Awaited<ReturnType<typeof createFileShareLink>>>
export type DownloadDictionaryReportResult = NonNullable<Awaited<ReturnType<typeof downloadDictionaryReport>>>
export type ListTransfersResult = NonNullable<Awaited<ReturnType<typeof listTransfers>>>
export type GetTransferBatchResult = NonNullable<Awaited<ReturnType<typeof getTransferBatch>>>
export type CancelTransferResult = NonNullable<Awaited<ReturnType<typeof cancelTransfer>>>
export type CommitTransferResult = NonNullable<Awaited<ReturnType<typeof commitTransfer>>>
export type DownloadTransferErrorsResult = NonNullable<Awaited<ReturnType<typeof downloadTransferErrors>>>
export type ExportTransferResult = NonNullable<Awaited<ReturnType<typeof exportTransfer>>>
export type PreviewTransferResult = NonNullable<Awaited<ReturnType<typeof previewTransfer>>>
