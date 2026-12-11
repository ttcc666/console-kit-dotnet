# 当前接口契约

唯一的 API 描述是由 ASP.NET Core 生成的 `Web/contracts/openapi.json`。七个模块使用
稳定的 operationId；Orval 生成客户端与 TanStack Query Hooks。没有历史 API 的别名或转发。

- 资源集合使用显式路径，如 `/members`、`/roles`、`/config`、`/jobs`。可创建集合使用
  POST，更新使用 PUT 加资源 ID。成员通过邀请加入，不提供直接创建成员的 POST。
- 分页查询支持 `page`、`pageSize`、`q`，带日期筛选的列表附 `from/to` Unix 秒。
  成员列表还支持 status、roles（逗号分隔）及 sort（asc 或 desc），并提供 facets 供界面展示筛选计数。
  响应有 `items/page/pageSize/total/totalPages/hasNext`；只有需要列表选项的特定资源才用 `options`。
  成员选项在 `/member-edit-options` 单独加载；通知只使用 `/delivery/options`。
- 通用可编辑记录更新必须提供 `editVersion`。缺失返回 `428/edit_version_required`，
  版本过期返回 `412/version_conflict`，二者都不写数据库。雪花 ID 在 JSON 中是字符串。
- API 请求使用 `Accept-Language` 协商 `zh-CN` 或 `en-US`；API 响应返回 `Content-Language` 并包含 `Vary: Accept-Language`。
- 错误使用同一套 HTTP 状态和问题结构：`type/title/status/error/code/traceId/errors/details/currentVersion/args`；`code` 与 `args` 是稳定机器契约，`error` 仅为兼容性文案。
  写请求需用 `GET /api/csrf` 取得的请求令牌。此检查不取代 Cookie、MFA、租户和权限约束。
- 菜单配置只用菜单树；CSV/XLSX 只用导入导出中心（预览、提交、取消、导出），下载是文件数据；
  PDF 是独立报告。OAuth 与微信支付仍按相应浏览器跳转和 Webhook 协议处理。
- 邀请、重置和入驻分别使用 `/auth/invite#token=…`、`/auth/reset#token=…` 与
  `/auth/onboarding#token=…`。令牌不随浏览器导航请求发送给服务器。
