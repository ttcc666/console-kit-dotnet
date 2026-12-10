# Integrations 模块

接入配置统一写入服务端 `appsettings.json`，敏感值放私有的 `appsettings.Local.json`。下文冒号表示 JSON 节点层级。

## Swagger + Knife4j

开发环境默认开放 OpenAPI 3.0 JSON `/openapi/v1.json`、Swagger UI `/swagger/index.html` 和实际 Knife4j UI `/knife4j/index.html`。`Docs:Enabled=false` 可关闭，生产环境不会挂载。生成文档来自 ASP.NET Core 路由，而不是静态示例；需要认证、双因素验证或租户权限的请求仍需要登录。调试修改接口时，先获取 `GET /api/csrf` 的 `token`，保留同一站点 Cookie，并加 `X-CSRF-TOKEN`。不要为 Swagger 调试关闭应用的 CSRF。

## SMTP 与腾讯云短信

外部通知与已经存在的站内通知分开，**默认关闭**，任何部署都不会自动对外发送。

- 发送接口：`POST /api/t/{tenant}/integrations/notify/mail` 或 `.../sms`，需要租户所有者 + 5 分钟内 MFA 确认 + CSRF。
- 邮件字段：`{requestId, recipient, subject, body}`。短信字段：`{requestId, recipient, parameters:[]}`。短信仅使用运维预审批的模板，不接受任意短信正文。
- `requestId` 是客户端针对每次实际操作生成并在重试中沿用的 UUID。查询：`GET /api/t/{tenant}/integrations/notify/{channel}/{id}`。受理状态不代表已送达。如果返回 `unknown` 或持续 `submitting`，先核对供应商回执，不能随意改编号重发。
- 邮件需要 `Integrations:Notify:Mail:Enabled=true`、`Mail:Host`、`Mail:Port`（默认 587，STARTTLS）、`Mail:From`；按服务商需要设置 `Mail:User`、`Mail:Password`。
- 腾讯云短信需要 `Integrations:Notify:Sms:Enabled=true`、`TencentSms:SecretId`、`TencentSms:SecretKey`、`TencentSms:SdkAppId`、`TencentSms:SignName`、`TencentSms:TemplateId`、`TencentSms:Region`。固定走 API 版本 2021-01-11；用最小权限子账号密钥，先完成短信签名、模板和收件人授权。
- 两条外部发送路径都需要至少 32 字符的随机 `Integrations:Notify:IdempotencyKey`。由密钥工具生成并写入权限受限的 appsettings.Local.json。死信复核完成前不要轮换。
- 运维配置收件人白名单，例：`Integrations:Notify:Recipients:demo:Email:0`、`Integrations:Notify:Recipients:demo:Sms:0`。短信使用 E.164 格式。JSON 配置也可使用同形数组。系统不会导入通讯录、不开放批量发送，也不允许请求自行设定白名单。
- 交易记录保留状态、渠道、发起者及带密钥请求摘要；不保存邮件/短信正文、号码、邮箱或服务端凭证。未接入生产短信/邮件服务前，不应启用。

## 微信小程序及 OAuth

`GET /api/wechat/options` 返回 `mini/oauth` 可用性布尔值；登录方式关闭时不可建立新会话。**不会根据微信资料、邮箱或手机号自动创建账号或赋权**，要求先绑定现有后台账号。

- 小程序：配置 `WeChat:Mini:Enabled`、`WeChat:Mini:AppId`、`WeChat:Mini:AppSecret`。客户端调用 `wx.login`，用新码 POST `/api/wechat/mini/login`（仅绑定后可登录），或在已登录的现有用户会话使用 `POST /api/wechat/mini/bind`，请求体为 `{code,password}`，需确认当前本地密码。通过 `/api/csrf` 取得防伪令牌；在小程序请求中保持同一 Cookie 会话，登录成功后重新取得令牌。服务端交换微信授权码，不转发或保存 `session_key`。管理员登录后仍走本系统 MFA，不绕过。
- 浏览器 OAuth：配置 `WeChat:OAuth:Enabled`、`WeChat:OAuth:AppId`、`WeChat:OAuth:AppSecret`、`WeChat:OAuth:RedirectUri`（HTTPS，路径必须为 `/auth/wechat/callback`，在微信登记）。`WeChat:OAuth:Mode` 可以为 `Web`（微信开放平台网站扫码登录，默认）或 `OfficialAccount`（公众号网页授权）。
- `GET /api/wechat/oauth/login` 发起授权；已登录用户用 `POST /api/wechat/oauth/bind` 提交 `{password}` 后由浏览器跳转返回的 `url` 完成绑定。HTTPS 安全 Cookie、受保护的短时 state 和现有身份检查用于防止 CSRF/换绑。绑定按应用隔开；不会跨 App ID 合并身份。
- AppSecret 只放服务器。反向代理与日志采集器应排除微信回调查询串中的 `code/state`。生产域名、TLS、微信白名单、小程序发布和真实微信账号联调由部署方验收。

## 微信支付 API v3

微信支付官方说明 **API v3 暂无独立沙箱**。模块提供真实协议适配器，未连接商户、未发起真实支付。本服务不包含收银台、商品、业务订单或可由客户端设定金额的下单 API。

- 商户回调启用配置：`WeChatPay:Enabled=true`、`WeChatPay:AppId`、`WeChatPay:MerchantId`、`WeChatPay:PublicKeyId`、`WeChatPay:ProviderPublicKeyPath`（可信微信支付 RSA 公钥 PEM 文件）及 32 字节 `WeChatPay:ApiV3Key`。使用微信支付公钥模式；切换公钥前先部署对应公钥及其 ID。
- 未来业务模块若要接入真实预支付，另需明确设置 `WeChatPay:AllowLivePrepay=true`、`WeChatPay:MerchantCertificateSerial`、`WeChatPay:MerchantPrivateKeyPath`、`WeChatPay:NotifyUrl`（HTTPS，路径 `/webhooks/wechat-pay`）。调用内部 `WeChatPayAdapter.CreatePrepayAsync(TrustedOrder)` 前，应由业务端建立并授权订单、从数据库读取金额及支付用户。不要把这个方法包装成接受任意金额、OpenID 的通用端点。
- 回调验证签名、公钥 ID、时间窗口和原始字节；AES-256-GCM 解密后核对可信意向金额、币种、商户及应用 ID，事件/交易号幂等。客户端支付成功界面不等于付款已入账。支付适配器没有退款或主动对账任务；遇到不确定的预下单响应须在商户侧对账，不能盲目重发。
- 独立 HTTP 夹具 `Server/Modules/Integrations/tests/pay_callback_smoke.py` 只使用本地临时 SQLite、生成 RSA/AES 测试密钥验证回调，Python 需安装 `cryptography`。先 `dotnet build Server` 再运行；它不会调用微信网络。

参考：[ASP.NET Core OpenAPI](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi)、[Knife4j .NET 集成](https://doc.xiaominfo.com/docs/action/dotnetcore-knife4j-guid)、[腾讯云发送短信](https://cloud.tencent.com/document/api/382/55981)、[微信小程序 code2Session](https://developers.weixin.qq.com/miniprogram/dev/OpenApiDoc/user-login/code2Session.html)、[微信网页授权](https://developers.weixin.qq.com/doc/offiaccount/OA_Web_Apps/Wechat_webpage_authorization.html)、[微信支付安全实践](https://pay.wechatpay.cn/doc/v3/merchant/4012073699)。

## 投递重放与对账

同一提交编号重放返回首次收件人快照。升级前的角色和部门批次没有记录目标 ID，此类旧编号重放返回 409，可从投递列表查看首次结果。

在部署配置目录运行 `Server notify-pending` 查看结果未知和超过一小时仍在提交的外部通知。运维核对供应商回执后运行 `Server notify-reconcile <tenant> <mail|sms> <request-id-N> <accepted|rejected>`。编号为 32 位无连字符 GUID。命令登记确认结果并写审计，重复确认相同结果可以安全重试。
