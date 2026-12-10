# Console Kit · 全新安装版

通用后台，不含业务模块。后端 ASP.NET Core 10、模块化单体 + DDD、SqlSugar Core；
前端 React、TypeScript、Vite、TanStack Router/Query、shadcn-admin。支持 SQLite 与 PostgreSQL，每套部署运行一个 Web 进程。

**请解压到独立目录，使用空数据库、新密钥目录和新文件目录。不要覆盖旧安装，
也不要复制旧 `appsettings.Local.json`。** 默认使用 `App_Data/clean/` 下的新路径；
连接已初始化的旧库或无本版版本记录的非空库会被拒绝，不会自动迁移或清空数据。

## Windows 快速启动

安装 .NET 10 SDK，在项目根目录用 PowerShell 运行：

```powershell
dotnet run --project Server -- schema-plan
dotnet run --project Server -- schema-apply
dotnet run --project Server -- bootstrap demo "示例组织" admin@example.test
dotnet run --project Server --no-launch-profile
```

`bootstrap` 会提示输入管理员密码，不要写在命令行里。浏览器访问
`http://127.0.0.1:5080`，用该邮箱登录并按提示绑定 MFA。打包后的前端已在
`Server/wwwroot`，只运行后台不需要安装 Node。

平台管理员权限按需单独授予：

```powershell
dotnet run --project Server -- platform-admin admin@example.test
```

### 开发环境一键初始化脚本与默认账号说明

如需在本地开发环境中一键建表、创建初始租户及平台管理员账号，可在项目根目录执行以下 PowerShell 脚本（仅限本地开发测试，勿用于生产环境）：

```powershell
$ErrorActionPreference = 'Stop'

$tenantSlug = 'alpha'
$tenantName = 'Alpha'
$adminEmail = 'admin@example.test'
$defaultPassword = '12345678'

function Invoke-Server([string[]]$Arguments, [string]$InputText = '') {
    $runArgs = @('run', '--project', 'Server\Server.csproj', '--framework', 'net10.0', '--no-launch-profile', '--') + $Arguments
    if ($InputText) {
        $InputText | & dotnet @runArgs
    } else {
        & dotnet @runArgs
    }
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed ($LASTEXITCODE): dotnet $($runArgs -join ' ')"
    }
}

# 1. 应用数据库迁移（幂等：已应用则跳过）
Invoke-Server @('schema-apply')

# 2. 创建默认租户（含默认菜单树、active 生命周期、所有者成员）及本地账号
Invoke-Server @('bootstrap', $tenantSlug, $tenantName, $adminEmail) ($defaultPassword + "`n")

# 3. 授予该账号平台管理员权限
Invoke-Server @('platform-admin', $adminEmail)

Write-Host "初始化完成：租户=$tenantSlug，账号=$adminEmail，密码=$defaultPassword"
```

- **默认登录信息**：邮箱 `admin@example.test`，密码 `12345678`，默认租户 `alpha`（同时为租户所有者与平台管理员；首次登录后按界面提示绑定 MFA 验证器即可进入控制台）。
- **密码长度策略（8–20 位）**：[Server/appsettings.json](Server/appsettings.json) 中的 `Auth:PasswordMinLength` / `Auth:PasswordMaxLength` 与 [IdentityContracts.cs](Server/Modules/Identity/Contracts/IdentityContracts.cs) 当前统一校验 **8–20 位** 密码，因此默认示例密码使用 8 位 `12345678`（6 位的 `123456` 会被拒绝）。
- **重建本地空库**：若本地 `Server/App_Data/clean` 保留了历史版本库导致启动校验拒绝迁移，先关闭服务进程并执行 `Remove-Item -Recurse -Force Server\App_Data\clean`，再重新运行上述初始化脚本即可。

## 配置与部署

配置只从 `Server/appsettings.json` 和可选的
`Server/appsettings.Local.json` 读取。可参考 `appsettings.Local.example.json` 创建新的覆盖文件。
PostgreSQL 指向专用空库，连接串写在覆盖文件的 `ConnectionStrings:Postgres`。
已有本发行线安装请按[停服升级与回滚流程](ops/db-migrations.md)操作。
网络地址、第三方集成、文件存储、日志与任务设置继续走 appsettings。生产开启 HTTPS；
本地测试可用默认回环地址。开发文档 UI 仅在开发环境且 `Docs:Enabled` 为 true 时启用。

现功能包括：控制台、用户和角色、组织和岗位、菜单、字典、配置、租户、MFA/会话、审计、
健康与监控、SignalR 在线用户和公告、文件存储、通用导入导出、定时任务、配置/模板版本、
多语言、通知投递、短信邮件、可选 OIDC 和微信集成。真实第三方集成需分别配置和验收。

## 接口和前端开发

安装 Node 24（契约生成最低 Node 22.18），进入 `Web`：

```powershell
npm ci
npm run api:sync
npm run api:check
npm test
npm run build
```

一套分页：`page/pageSize/q` → `items/page/pageSize/hasNext`。
各资源有明确 URL，例如 `GET /api/t/{tenant}/members`、`POST /api/t/{tenant}/roles`、
`PUT /api/t/{tenant}/roles/{id}`。可编辑记录的更新必须传读到的 `editVersion`。
按钮和文件、实时或第三方协议各自保留必要的协议类型，不为旧版增加别名。

详见 [OpenAPI 工作流](OPENAPI-WORKFLOW.md)、
[架构](ARCHITECTURE.md) 和 [PostgreSQL 新建与备份](ops/db-postgres.md)。
