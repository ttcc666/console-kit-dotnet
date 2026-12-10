using ConsoleKit.Integrations.Delivery;
using ConsoleKit.Operations;
using static ConsoleKit.Infrastructure.Foundation.ApiSpec;

namespace ConsoleKit.Integrations;

internal static class IntegrationsSpecs
{
    /// <summary>描述外部服务可用性。</summary>
    internal sealed record IntegrationFlags(bool Mail, bool Sms, bool WechatMini, bool WechatOAuth, bool WechatPay, bool Docs);

    /// <summary>描述微信登录能力。</summary>
    internal sealed record WeChatFlags(bool Mini, bool Oauth);

    /// <summary>描述微信支付错误。</summary>
    internal sealed record WeChatPayError(string Error);

    /// <summary>描述加密支付回调资源。</summary>
    internal sealed record WeChatPayResource(string Algorithm, string Original_type, string Ciphertext, string Nonce, string? Associated_data = null);

    /// <summary>描述微信支付回调信封。</summary>
    internal sealed record WeChatPayNotification(string Id, string Event_type, WeChatPayResource Resource);

    /// <summary>描述通知提交状态。</summary>
    internal sealed record NotificationResult(string Status, string RequestId);

    /// <summary>描述通知目标选项。</summary>
    internal sealed record DeliveryOptions(IdName[] Recipients, IdName[]? Roles, IdName[]? Departments);

    /// <summary>描述通知批次和阅读计数。</summary>
    internal sealed record DeliveryDetail(DeliveryItem Item, string Body, int ReadCount, string? CategoryId = null, string? CategoryName = null);

    internal sealed record MessageCategoryTree(MessageCategoryNode[] Items, MessageCategoryItem[] FlatItems);

    internal static readonly Operation GetIntegrationFlags = new("getIntegrationFlags", "Integrations", Json<IntegrationFlags>(200), null, LegalErrors);
    internal static readonly Operation ReceiveWeChatPay = new("receiveWeChatPay", "Integrations", Empty(204), typeof(WeChatPayNotification), [400, 401, 404, 409, 413, 422, 500]);
    internal static readonly Operation CallbackWeChatOAuth = new("callbackWeChatOAuth", "Integrations", Empty(302), null, [404, 429]);
    internal static readonly Operation GetWeChatFlags = new("getWeChatFlags", "Integrations", Json<WeChatFlags>(200), null, LegalErrors);
    internal static readonly Operation LoginWeChatMini = new("loginWeChatMini", "Integrations", Empty(204), null, LegalErrors);
    internal static readonly Operation BindWeChatMini = new("bindWeChatMini", "Integrations", Empty(204), null, LegalErrors);
    internal static readonly Operation StartWeChatOAuth = new("startWeChatOAuth", "Integrations", Empty(302), null, LegalErrors);
    internal static readonly Operation BindWeChatOAuth = new("bindWeChatOAuth", "Integrations", Json<UrlResult>(200), null, LegalErrors);
    internal static readonly Operation SendProviderNotification = new("sendProviderNotification", "Integrations", Json<NotificationResult>(200), null, [.. LegalErrors, 429, 502, 503]);
    internal static readonly Operation GetProviderNotification = new("getProviderNotification", "Integrations", Json<StatusResult>(200), null, LegalErrors);
    internal static readonly Operation GetDeliveryOptions = new("getDeliveryOptions", "Integrations", Json<DeliveryOptions>(), null, LegalErrors);
    internal static readonly Operation ListDelivery = new("listDelivery", "Integrations", Json<PageResponse<DeliveryItem>>(200), null, LegalErrors);
    internal static readonly Operation GetDelivery = new("getDelivery", "Integrations", Json<DeliveryDetail>(200), null, LegalErrors);
    internal static readonly Operation ListDeliveryRecipients = new("listDeliveryRecipients", "Integrations", Json<PageResponse<Inbox.RecipientReadItem>>(200), null, LegalErrors);
    internal static readonly Operation ListMessageCategories = new("listMessageCategories", "Integrations", Json<MessageCategoryTree>(200), null, LegalErrors);
    internal static readonly Operation CreateMessageCategory = new("createMessageCategory", "Integrations", Json<IdResult>(201), null, LegalErrors);
    internal static readonly Operation UpdateMessageCategory = new("updateMessageCategory", "Integrations", Empty(204), null, LegalErrors);
    internal static readonly Operation DeleteMessageCategory = new("deleteMessageCategory", "Integrations", Empty(204), null, LegalErrors);
    internal static readonly Operation QueueDelivery = new("queueDelivery", "Integrations", Json<DeliveryItem>(202), null, LegalErrors);
    internal static readonly Operation RetryDelivery = new("retryDelivery", "Integrations", Empty(202), null, LegalErrors);
}
