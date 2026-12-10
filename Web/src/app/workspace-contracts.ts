// 校验工作区上下文和集成状态的接口响应，供页面判断功能可用性。
import { z } from 'zod';
export const workspaceContextSchema = z.object({
  owner: z.boolean(),
  nodeIds: z.array(z.string()),
  operationIds: z.array(z.string()),
  legacyOperationIds: z.array(z.string()),
  modules: z.array(
    z.object({
      key: z.string(),
      label: z.string(),
      visible: z.boolean(),
      editable: z.boolean(),
      order: z.number(),
    }),
  ),
  additionalPages: z.array(z.string()),
  grants: z.array(z.string()),
});
export const integrationStatusSchema = z.object({
  mail: z.boolean(),
  sms: z.boolean(),
  wechatMini: z.boolean(),
  wechatOAuth: z.boolean(),
  wechatPay: z.boolean(),
  docs: z.boolean(),
});
export type WorkspaceContext = z.infer<typeof workspaceContextSchema>;
export type IntegrationStatus = z.infer<typeof integrationStatusSchema>;
