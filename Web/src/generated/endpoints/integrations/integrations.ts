/**
 * Generated from ASP.NET Core OpenAPI by Orval. Do not edit.
 */
import type {
  CallbackWeChatOAuthParams,
  Delivery,
  DeliveryInput,
  ListDeliveryParams,
  ListDeliveryRecipientsParams,
  MessageCategoryInput,
  ReceiveWeChatPayBody,
  ResponseDeliveryDetail,
  ResponseDeliveryItem,
  ResponseDeliveryOptions,
  ResponseIdResult,
  ResponseIntegrationFlags,
  ResponseMessageCategoryTree,
  ResponseNotificationResult,
  ResponsePagedDeliveryItem,
  ResponsePagedRecipientReadItem,
  ResponseStatusResult,
  ResponseUrlResult,
  ResponseWeChatFlags,
  WeChatCodeInput
} from '../../model';

import { orvalRequest } from '../../../shared/api/orval';
import type { BodyType } from '../../../shared/api/orval';


type SecondParameter<T extends (...args: never) => unknown> = Parameters<T>[1];


  /**
 * @summary Read enabled integration flags without disclosing configuration.
 */
export const getIntegrationFlags = (

 options?: SecondParameter<typeof orvalRequest<ResponseIntegrationFlags>>,) => {
      return orvalRequest<ResponseIntegrationFlags>(
      {url: `/api/integrations/status`, method: 'GET'
    },
      options);
    }
  export const listDelivery = (
    tenant: string,
    params?: ListDeliveryParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedDeliveryItem>>,) => {
      return orvalRequest<ResponsePagedDeliveryItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/delivery`, method: 'GET',
        params
    },
      options);
    }
  export const queueDelivery = (
    tenant: string,
    deliveryInput: BodyType<DeliveryInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseDeliveryItem>>,) => {
      return orvalRequest<ResponseDeliveryItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/delivery`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: deliveryInput
    },
      options);
    }
  export const getDeliveryOptions = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseDeliveryOptions>>,) => {
      return orvalRequest<ResponseDeliveryOptions>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/delivery/options`, method: 'GET'
    },
      options);
    }
  export const getDelivery = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<ResponseDeliveryDetail>>,) => {
      return orvalRequest<ResponseDeliveryDetail>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/delivery/${encodeURIComponent(String(id))}`, method: 'GET'
    },
      options);
    }
  export const listDeliveryRecipients = (
    tenant: string,
    id: string,
    params?: ListDeliveryRecipientsParams,
 options?: SecondParameter<typeof orvalRequest<ResponsePagedRecipientReadItem>>,) => {
      return orvalRequest<ResponsePagedRecipientReadItem>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/delivery/${encodeURIComponent(String(id))}/recipients`, method: 'GET',
        params
    },
      options);
    }
  export const retryDelivery = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/delivery/${encodeURIComponent(String(id))}/retry`, method: 'POST'
    },
      options);
    }
  /**
 * @summary Submit a single notification to an explicitly allowlisted recipient.
 */
export const sendProviderNotification = (
    tenant: string,
    channel: string,
    delivery: BodyType<Delivery>,
 options?: SecondParameter<typeof orvalRequest<ResponseNotificationResult>>,) => {
      return orvalRequest<ResponseNotificationResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/integrations/notify/${encodeURIComponent(String(channel))}`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: delivery
    },
      options);
    }
  /**
 * @summary Check whether a notification submission was accepted.
 */
export const getProviderNotification = (
    tenant: string,
    channel: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<ResponseStatusResult>>,) => {
      return orvalRequest<ResponseStatusResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/integrations/notify/${encodeURIComponent(String(channel))}/${encodeURIComponent(String(id))}`, method: 'GET'
    },
      options);
    }
  export const listMessageCategories = (
    tenant: string,
 options?: SecondParameter<typeof orvalRequest<ResponseMessageCategoryTree>>,) => {
      return orvalRequest<ResponseMessageCategoryTree>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/message-categories`, method: 'GET'
    },
      options);
    }
  export const createMessageCategory = (
    tenant: string,
    messageCategoryInput: BodyType<MessageCategoryInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseIdResult>>,) => {
      return orvalRequest<ResponseIdResult>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/message-categories`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: messageCategoryInput
    },
      options);
    }
  export const deleteMessageCategory = (
    tenant: string,
    id: string,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/message-categories/${encodeURIComponent(String(id))}`, method: 'DELETE'
    },
      options);
    }
  export const updateMessageCategory = (
    tenant: string,
    id: string,
    messageCategoryInput: BodyType<MessageCategoryInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/t/${encodeURIComponent(String(tenant))}/message-categories/${encodeURIComponent(String(id))}`, method: 'PUT',
      headers: {'Content-Type': 'application/json', },
      data: messageCategoryInput
    },
      options);
    }
  /**
 * @summary Link a proven mini-program account to the currently authenticated account.
 */
export const bindWeChatMini = (
    weChatCodeInput: BodyType<WeChatCodeInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/wechat/mini/bind`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: weChatCodeInput
    },
      options);
    }
  /**
 * @summary Exchange wx.login code and sign into an already linked account.
 */
export const loginWeChatMini = (
    weChatCodeInput: BodyType<WeChatCodeInput>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/api/wechat/mini/login`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: weChatCodeInput
    },
      options);
    }
  /**
 * @summary Start WeChat OAuth identity linking with password confirmation.
 */
export const bindWeChatOAuth = (
    weChatCodeInput: BodyType<WeChatCodeInput>,
 options?: SecondParameter<typeof orvalRequest<ResponseUrlResult>>,) => {
      return orvalRequest<ResponseUrlResult>(
      {url: `/api/wechat/oauth/bind`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: weChatCodeInput
    },
      options);
    }
  /**
 * @summary Start state-protected WeChat OAuth browser sign-in.
 */
export const startWeChatOAuth = (

 options?: SecondParameter<typeof orvalRequest<unknown>>,) => {
      return orvalRequest<unknown>(
      {url: `/api/wechat/oauth/login`, method: 'GET'
    },
      options);
    }
  /**
 * @summary Read the public availability of WeChat login methods.
 */
export const getWeChatFlags = (

 options?: SecondParameter<typeof orvalRequest<ResponseWeChatFlags>>,) => {
      return orvalRequest<ResponseWeChatFlags>(
      {url: `/api/wechat/options`, method: 'GET'
    },
      options);
    }
  /**
 * @summary Receive the WeChat OAuth browser redirect.
 */
export const callbackWeChatOAuth = (
    params?: CallbackWeChatOAuthParams,
 options?: SecondParameter<typeof orvalRequest<unknown>>,) => {
      return orvalRequest<unknown>(
      {url: `/auth/wechat/callback`, method: 'GET',
        params
    },
      options);
    }
  /**
 * @summary Receive a signed WeChat Pay payment notification.
 */
export const receiveWeChatPay = (
    receiveWeChatPayBody: BodyType<ReceiveWeChatPayBody>,
 options?: SecondParameter<typeof orvalRequest<void>>,) => {
      return orvalRequest<void>(
      {url: `/webhooks/wechat-pay`, method: 'POST',
      headers: {'Content-Type': 'application/json', },
      data: receiveWeChatPayBody
    },
      options);
    }
  export type GetIntegrationFlagsResult = NonNullable<Awaited<ReturnType<typeof getIntegrationFlags>>>
export type ListDeliveryResult = NonNullable<Awaited<ReturnType<typeof listDelivery>>>
export type QueueDeliveryResult = NonNullable<Awaited<ReturnType<typeof queueDelivery>>>
export type GetDeliveryOptionsResult = NonNullable<Awaited<ReturnType<typeof getDeliveryOptions>>>
export type GetDeliveryResult = NonNullable<Awaited<ReturnType<typeof getDelivery>>>
export type ListDeliveryRecipientsResult = NonNullable<Awaited<ReturnType<typeof listDeliveryRecipients>>>
export type RetryDeliveryResult = NonNullable<Awaited<ReturnType<typeof retryDelivery>>>
export type SendProviderNotificationResult = NonNullable<Awaited<ReturnType<typeof sendProviderNotification>>>
export type GetProviderNotificationResult = NonNullable<Awaited<ReturnType<typeof getProviderNotification>>>
export type ListMessageCategoriesResult = NonNullable<Awaited<ReturnType<typeof listMessageCategories>>>
export type CreateMessageCategoryResult = NonNullable<Awaited<ReturnType<typeof createMessageCategory>>>
export type DeleteMessageCategoryResult = NonNullable<Awaited<ReturnType<typeof deleteMessageCategory>>>
export type UpdateMessageCategoryResult = NonNullable<Awaited<ReturnType<typeof updateMessageCategory>>>
export type BindWeChatMiniResult = NonNullable<Awaited<ReturnType<typeof bindWeChatMini>>>
export type LoginWeChatMiniResult = NonNullable<Awaited<ReturnType<typeof loginWeChatMini>>>
export type BindWeChatOAuthResult = NonNullable<Awaited<ReturnType<typeof bindWeChatOAuth>>>
export type StartWeChatOAuthResult = NonNullable<Awaited<ReturnType<typeof startWeChatOAuth>>>
export type GetWeChatFlagsResult = NonNullable<Awaited<ReturnType<typeof getWeChatFlags>>>
export type CallbackWeChatOAuthResult = NonNullable<Awaited<ReturnType<typeof callbackWeChatOAuth>>>
export type ReceiveWeChatPayResult = NonNullable<Awaited<ReturnType<typeof receiveWeChatPay>>>
