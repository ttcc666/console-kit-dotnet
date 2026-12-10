# 前端模块化约定

本版本使用 Vite、TypeScript、React、TanStack Router、TanStack Query、Zustand、React Hook Form、Zod、Tailwind CSS、shadcn/ui、lucide-react、Axios、react-i18next 和 Biome。沿用固定版本的 shadcn-admin 模板。它仍与 ASP.NET Core 同源部署，不增加服务或前端运行依赖。

- `Web/src/main.tsx` 只挂载 React；`app/App.tsx` 只把登录边界和工作空间组装起来。
- `app/Workspace.tsx` 管理租户选择、导航菜单和页面装载。`app/router.tsx` 用 TanStack Router 管理浏览器历史和地址。`app/routes.ts` 从构建生成的页面清单加载对应的 React 组件。
- `features/<功能域>/pages.tsx` 是功能域的懒加载入口。登录和 MFA 是启动边界，个人资料有独立懒加载入口。七个功能域各有独立的构建入口，不同页面可共享通用依赖，不代表拆成独立应用。
- 功能域拥有自己的表单、详情和列表动作。例如 `features/configuration/records.tsx` 定义字典和配置字段，`features/tenancy/records.tsx` 处理成员、邀请和角色，`features/operations/records.tsx` 处理收件箱和任务表单。
- `shared/records/` 只定义通用记录页：服务端分页、筛选、独立查看/编辑弹窗，以及 HTTP 412 后避免重复提交流程。通过配置和组件插槽接收各功能的字段和动作，不引用具体功能域。
- `shared/api/client.ts` 统一处理同源请求、CSRF 和错误，功能域组织自己的调用。租户或页面变化会重新挂载功能页，旧请求由通用查询钩子取消；旧列表、筛选值和编辑草稿不跨租户保留。表格偏好仍按账号和租户保存。

## 依赖规则

`app → features → shared/components`。模块不能反向依赖应用，公共层不能依赖业务；确实要共享功能时，只引用该功能的 `index.ts` 公开入口。现在字典只通过 Files 的公开入口复用导入导出面板。新增模块先实现功能页，再登记懒加载入口，不把逻辑加到 App。

```bash
cd Web
npm ci
npm run build
cd ..
node Web/verify-imports.mjs
node Web/verify-modules.mjs
node Web/verify-controls.mjs
```

`verify-modules.mjs` 检查依赖方向、功能域循环依赖、App 体积约束及七个独立构建入口。`verify-chromium.mjs` 在临时 ASP.NET 测试实例上验证模块按需加载、登录/MFA、配置编辑与分页，以及可选的双租户切换。双租户测试用同一临时账号创建第二个租户，然后把第二个租户名称设为 `CONSOLE_UI_SECOND_TENANT`；这仅是测试脚本入参，不是部署配置。

## TypeScript、请求和表单

- `src/` 的业务代码使用 `.ts` / `.tsx`。`npm run build` 先跑 `npm run typecheck`。全项目检查空值、属性和组件类型；`tsconfig.core.json` 额外严格检查 API 层、核心会话、表单适配器和关键契约。旧模块仍保留 `LegacyPayload` 兼容动态字段；新接口优先声明完整的 Zod 响应，而不是继续扩大兼容类型。
- `shared/api/client.ts` 是浏览器发出业务 HTTP 请求的唯一入口，内部只有一个 Axios 实例。它统一同源 Cookie、CSRF、JSON/FormData、响应解析、取消请求及下载，保留服务端 HTTP 状态、业务码、错误字段、追踪 ID 和 `Retry-After`。不重试写操作，不持久化凭据。声明新接口时优先调用 `api.get(path,schema)`、`api.post(path,body,schema)`、`api.put(path,body,schema)`；没有 JSON 正文的操作用 `api.send`。
- `shared/api/contracts.ts` 提供分页、查询参数和租户路径；登录、工作空间上下文及通用记录响应做运行时校验。历史专用列表也校验 `items/page/pageSize/hasNext`，并保留模块扩展字段。雪花 ID 继续当字符串处理。
- [TanStack Query](https://tanstack.com/query/latest/docs/framework/react/guides/query-functions) 统一请求的加载状态、取消信号、轮询与主动刷新。查询以完整同源路径区分租户，不持久化查询缓存；不自动重试、不在切回窗口时自动刷新、无订阅即回收。登出、会话失效和重新登录前清理查询。
- [React Hook Form + Zod resolver](https://github.com/react-hook-form/resolvers#zod) 通过 `shared/forms/useSchemaForm.ts` 复用。登录和成员邀请已接入；通用记录编辑校验必填项与并发版本。未重写每个历史表单；后端验证和授权始终是最终判断。

### 开发时新增可绑定页面

在 `Web/src/features/<功能域>/` 下创建 `<component-key>.page.tsx` 并默认导出 React 组件。构建自动发现该入口，默认使用租户范围，组件键取文件名。例如 `invoice-summary.page.tsx` 对应 `invoice-summary`。同一范围内组件键必须唯一。

页面需要中文名称、平台身份条件或可授权按钮时，在同目录的 `*.pages.json` 中声明该组件一次。`module` 相对此文件，`export` 指向真实导出，`readOperations` 登记加载页面所需的接口，`actions[].operationIds` 登记按钮所需的接口。例如文件管理把上传、下载、删除分别声明，授权者可以单独选择。每个接口仍执行自己的用户身份和数据范围检查。可参照 `Web/src/features/files/catalog.pages.json` 和 `Web/src/features/configuration/config-history.page.tsx`。

从仓库根目录执行 `npm.cmd --prefix Web run build -- --emptyOutDir=false` 和 `dotnet build Server/Server.csproj --nologo`。Vite 与 MSBuild 都使用 `Web/page-catalog.mjs`，发布时配套部署生成的 `wwwroot` 和服务端程序集。部署后可以在菜单管理中选择该组件，维护菜单路径、标题和授权。

验证：在 `Web/` 执行 `npm ci`、`npm run test`、`npm run build`。请求测试覆盖同源/CSRF、JSON/文件上传、标准错误、取消、无响应体以及分页/登录契约。再从根目录运行前端模块与 Chromium 校验。

## 刷新范围

普通导航只换页面，工作空间的上下文、菜单树和翻译不刷新。菜单、角色或成员权限变更只刷新导航相关数据；编辑翻译或导入语言覆盖只刷新翻译。MFA 等认证状态变化显式刷新账号；匿名和已登录启动都只读取一次 `/api/me`，等待 MFA 时不加载可能触发额外校验的翻译请求。

成员页用 `includeOptions=false` 读取轻量列表，部门／角色／岗位选项在打开编辑弹窗时请求。老客户端继续使用默认完整响应。详见 [API 约定](API-CONTRACT.md)。

前端网络验收包含匿名打开、登录启动、完成 MFA、已登录重新载入、成员→角色导航的请求计数。如果测试租户有非所有者成员，可设置 `CONSOLE_UI_TEST_MEMBER` 为该测试邮箱，额外验证只读查看不请求编辑选项、打开编辑器请求一次。测试输入不用于部署配置。

## 路由、界面状态与国际化

- `/` 仍是登录／租户选择入口；`/workspace/$tenant/$section` 是租户功能地址，`/platform/$section` 是平台功能地址。可复制地址、刷新直达、前进／后退。原 `/#invite=…`、`/#reset=…`、`/#tenant-onboarding=…` 仍按原用途处理。前端导航不替代服务器授权。
- Zustand 每次登录工作空间时创建独立的内存 store，只管理导航、翻译和实时状态的刷新计数。当前页面以 URL 为准，远端数据归 TanStack Query，表单草稿仍留在功能页。不把会话、权限或查询数据写入浏览器持久化存储。
- react-i18next 读取账号语言和当前租户的覆盖字典，按租户隔离，已有翻译键可用于菜单、认证界面和显示偏好；历史页面仍有部分中文静态文案，不代表全站都已翻译。
- 在 `Web/` 运行 `npm run lint` 检查格式和选定的正确性规则，运行 `npm run format` 格式化。Biome 不改固定提交的 shadcn/ui 原件，构建时会先过 Biome 和 TypeScript 检查。
