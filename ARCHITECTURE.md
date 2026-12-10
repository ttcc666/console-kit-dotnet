# 模块与部署

单实例模块化单体，保持领域、应用、基础设施与 HTTP 路由边界。
Identity、Tenancy、Configuration、Operations、Realtime、Files、Integrations
在一个宿主组合，各自注册拥有的路由。共享分页、租户事务、版本检查与 OpenAPI 规则
不作为额外请求入口，也不转发旧版 API。

前端按同样七个功能边界懒加载。路由使用 TanStack Router；服务端数据使用 TanStack Query，
界面状态使用 Zustand。Orval 生成的请求与统一 Axios 层连接后端。菜单和按钮不承担服务端鉴权。
表单和只读详情使用独立的弹窗，表单校验以 Zod/RHF 和后端入口校验为准。

部门的列表、保存和父子关系校验由 Tenancy 负责。共享端点在同一事务中执行租户权限检查、编辑版本检查和审计。单个 Web 进程仍会并发处理请求与后台任务，因此写事务和租户锁同样适用于单实例。

SignalR 在线列表由宿主内的 `PresenceDirectory` 维护。重启后，客户端用有效会话重新连接并登记，在线列表随连接恢复。

数据库使用 SqlSugar 实体。首次安装使用空库，后续更新按本发行线的迁移记录和实际表结构校验。部署与恢复步骤见[数据库升级说明](ops/db-migrations.md)。
