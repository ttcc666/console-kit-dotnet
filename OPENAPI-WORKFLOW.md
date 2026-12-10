# OpenAPI 与生成客户端

ASP.NET Core 从已映射端点的元数据导出 OpenAPI。在注册处使用 `WithMetadata` 绑定操作定义和权限分类，共享集合按模块与资源键生成操作定义。已公开端点缺少操作定义时导出会失败。

进入 `Web`，准备 .NET 10 SDK 与 Node 22.18+（推荐 Node 24）：

```sh
npm ci
npm run api:sync
npm run api:check
npm test
npm run build
```

生成物：`contracts/openapi.json`、`src/generated/console-api.ts`、`src/generated/routes.ts`。
不要手改。修改后端后，重新生成并提交上述文件。CI 检查产物是否漂移，并验证真实 HTTP 响应。

导出使用临时目录和仓库的默认 appsettings，不启动服务器、连接数据库或执行迁移。
Orval 和动态组件共用 Axios 传输、Cookie、CSRF、取消信号和统一错误。下载、回调、SignalR 不强制 JSON。
