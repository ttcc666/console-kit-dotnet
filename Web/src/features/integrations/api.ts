// 定义消息分类、站内通知投递与外部渠道的请求响应契约并集中校验服务端返回值。
import {
  createMessageCategory,
  deleteMessageCategory,
  getDelivery,
  getDeliveryOptions,
  getProviderNotification,
  listDelivery,
  listDeliveryRecipients,
  listMessageCategories,
  queueDelivery,
  retryDelivery,
  sendProviderNotification,
  updateMessageCategory,
} from '@/generated/endpoints/integrations/integrations';
import type {
  Delivery,
  DeliveryInput,
  ListDeliveryParams,
  ListDeliveryRecipientsParams,
  MessageCategoryInput,
  ResponseIntegrationFlags,
} from '@/generated/model';
import { pageSchema } from '@/shared/api/contracts';
import { tenantFromBase } from '@/shared/api/operation';
import { z } from 'zod';

export type {
  Delivery,
  DeliveryInput,
  ListDeliveryParams,
  ListDeliveryRecipientsParams,
  MessageCategoryInput,
  ResponseIntegrationFlags,
};

export const messageCategorySchema = z.object({
  id: z.string(),
  parentId: z.string().nullable(),
  name: z.string(),
  code: z.string(),
  sortOrder: z.number().int(),
  enabled: z.boolean(),
});
export const messageCategoryTreeSchema = z.object({
  flatItems: z.array(messageCategorySchema),
});

export type CategoryOptionNode = {
  id: string;
  name: string;
  children?: CategoryOptionNode[];
};

const categoryOptionNodeSchema: z.ZodType<CategoryOptionNode> = z.lazy(() =>
  z.object({
    id: z.string(),
    name: z.string(),
    children: z.array(categoryOptionNodeSchema).optional(),
  }),
);

const idNameSchema = z.object({ id: z.string(), name: z.string() });

export const deliveryOptionsSchema = z.object({
  recipients: z.array(idNameSchema),
  roles: z.array(idNameSchema).nullable().optional(),
  departments: z.array(idNameSchema).nullable().optional(),
  categories: z.array(categoryOptionNodeSchema).optional(),
});

export const deliveryItemSchema = z.object({
  id: z.string(),
  title: z.string(),
  audience: z.string(),
  status: z.string(),
  attempts: z.number().int(),
  receiptCount: z.number().int(),
  failedCount: z.number().int(),
  createdAt: z.number(),
  updatedAt: z.number(),
  version: z.number().int(),
});

export const deliveryPageSchema = pageSchema(deliveryItemSchema);

export const deliveryDetailSchema = z.object({
  item: deliveryItemSchema,
  body: z.string(),
  readCount: z.number().int(),
  categoryId: z.string().nullable().optional(),
  categoryName: z.string().nullable().optional(),
});

export const recipientReadItemSchema = z.object({
  userId: z.string(),
  email: z.string(),
  seen: z.boolean(),
  deliveredAt: z.number(),
  readAt: z.number().nullable(),
});
export const recipientReadPageSchema = pageSchema(recipientReadItemSchema);

const notificationResultSchema = z.object({ status: z.string(), requestId: z.string() });
const statusResultSchema = z.object({ status: z.string() });

export type MessageCategory = z.infer<typeof messageCategorySchema>;
export type DeliveryOptionsData = z.infer<typeof deliveryOptionsSchema>;
export type DeliveryItem = z.infer<typeof deliveryItemSchema>;
export type DeliveryDetailData = z.infer<typeof deliveryDetailSchema>;
export type RecipientReadItem = z.infer<typeof recipientReadItemSchema>;

export async function fetchMessageCategories(base: string, signal?: AbortSignal) {
  return messageCategoryTreeSchema.parse(await listMessageCategories(tenantFromBase(base), { signal }));
}

export function saveMessageCategory(base: string, id: string | null, input: MessageCategoryInput) {
  const tenant = tenantFromBase(base);
  return id ? updateMessageCategory(tenant, id, input) : createMessageCategory(tenant, input);
}

export function removeMessageCategory(base: string, id: string) {
  return deleteMessageCategory(tenantFromBase(base), id);
}

export async function fetchDeliveries(base: string, params: ListDeliveryParams, signal?: AbortSignal) {
  return deliveryPageSchema.parse(await listDelivery(tenantFromBase(base), params, { signal }));
}

export async function fetchDeliveryDetail(base: string, id: string, signal?: AbortSignal) {
  return deliveryDetailSchema.parse(await getDelivery(tenantFromBase(base), id, { signal }));
}

export async function fetchDeliveryRecipients(
  base: string,
  id: string,
  params: ListDeliveryRecipientsParams,
  signal?: AbortSignal,
) {
  return recipientReadPageSchema.parse(
    await listDeliveryRecipients(tenantFromBase(base), id, params, { signal }),
  );
}

export async function fetchDeliveryOptions(base: string, signal?: AbortSignal) {
  return deliveryOptionsSchema.parse(await getDeliveryOptions(tenantFromBase(base), { signal }));
}

export async function sendTenantDelivery(base: string, input: DeliveryInput) {
  return deliveryItemSchema.parse(await queueDelivery(tenantFromBase(base), input));
}

export function retryTenantDelivery(base: string, id: string) {
  return retryDelivery(tenantFromBase(base), id, { emptyStatus: 202 });
}

export async function sendExternalNotification(base: string, channel: string, payload: Delivery) {
  return notificationResultSchema.parse(
    await sendProviderNotification(tenantFromBase(base), channel, payload),
  );
}

export async function fetchExternalNotificationStatus(base: string, channel: string, requestId: string) {
  return statusResultSchema.parse(await getProviderNotification(tenantFromBase(base), channel, requestId));
}
