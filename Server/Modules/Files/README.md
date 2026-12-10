# 文件、导入导出和 PDF

接入配置统一写入服务端 `appsettings.json`，敏感值放私有的 `appsettings.Local.json`。下文冒号表示 JSON 节点层级。

## 文件管理

文件元数据保存在当前 SQLite 或 PostgreSQL 数据库的 `file_assets` 表；实际字节不进入数据库。后端依据当前认证会话、有效租户成员资格及 `files:read` 或 `files:write` 校验每个请求。写权限包含读取；上传、删除会写审计。下载总是附件，文件内容不会被本应用执行或公开。数据库 ID 和租户标识决定对象路径，文件名只用于展示及下载。未指定 provider 时采用配置的默认值。

| 配置项（appsettings JSON 路径） | 示例与注意事项 |
| --- | --- |
| `Files:Root` | 本地文件/暂存的私有目录；默认 `Server/App_Data/files`，不能用 wwwroot。应该是仅给应用账号写入权限的专用、非符号链接目录。 |
| `Files:MaxFileBytes` / `Files:QuotaBytes` | 默认每文件 10 MiB，每租户 100 MiB；单件上限 16 MiB，应用事务按租户统计字节。反代请求体限制也要覆盖表单开销。 |
| `Files:DefaultProvider` | `local`（默认）、`oss` 或 `cos`；历史对象始终使用记录的 provider。 |
| `Files:Oss:Endpoint` / `Bucket` / `AccessKeyId` / `AccessKeySecret` | 阿里云 OSS 地域 HTTPS Endpoint、私有桶与最小权限身份。例：`https://oss-cn-hangzhou.aliyuncs.com`。每个字段分别在 `Files:Oss:` 之下。 |
| `Files:Cos:Region` / `Bucket` / `SecretId` / `SecretKey` | 腾讯云 COS 地域，如 `ap-guangzhou`；私有桶名包括 APPID，如 `private-console-1250000000`。SDK 由地域决定 HTTPS Endpoint。每个字段分别在 `Files:Cos:` 之下。 |

云 SDK 直接访问私有桶的 `consolekit/<tenant>/<snowflake-id>` 前缀；无需给用户发签名 URL。控制台不会修改桶 ACL。建议只授予以上前缀的 Put/Get/Delete 对象权限，使用 Secrets Manager 注入密钥，不经由系统配置页面、命令行日志或源码存储。改用另一个 bucket 或 prefix 前迁移实际对象，不能仅修改配置。云桶版本化/对象锁可能保留底层历史版本；页面删除只移除当前可见对象。

新增供应商时实现 `IFileStorageProvider`（名称、写入、打开、移除），启动时登记为线程安全单例：`services.AddSingleton<IFileStorageProvider, MyProvider>()`。实现要求：使用 `FileAsset.ObjectKey`、拒绝不期望的大小、使用私有存储或受限目录，不返回面向公网的直接下载地址。注册名需小写且唯一，持久化后保持稳定。模块启动不需要外部存储；只在配置 OSS/COS 后才初始化对应客户端。

上游请求中断或进程异常可能保留 `uploading/failed/deleting` 记录用于运维核对，仍计入配额；先核对对象存在性与审计，再走受控清理，不要批量盲删。在生产设置保留期限与备份策略；本地目录或云对象**不包含在数据库归档中**，恢复演练需配合文件目录/云对象版本快照。双活实例使用本地存储时必须共享同一个受保护文件卷，否则应使用私有对象存储。处理来源不可信的附件时，生产需在允许下载前接入恶意文件扫描/隔离；本模块未进行杀毒。

## CSV 与 Magicodes.IE XLSX

选择 UTF‑8 CSV 或标准 `.xlsx`。外部字典文件使用 `Group,Key,Label,Active` 表头。本系统导出的 CSV 在第一个列名前加 `ConsoleKit CSV v2: `，请保留该标识，以便导入时无损还原电子表格安全转义和原始单引号。旧版或外部 CSV 含有可能是转义符的单引号时，预检提示确认；选择保留原样或从源系统重新导出。XLSX 使用文本单元格，导入时检查公式、宏及外部引用。

使用导入导出中心预览创建、更新和错误数，再确认提交。默认不覆盖已有记录；确认覆盖时传 `replace=true`。预览并不锁定数据，提交时重新核对。

## HTML 模板 PDF

安装近期维护版 **WeasyPrint** 及其字体/系统依赖。Linux 可参考官方文档部署；Windows 可安装 WeasyPrint Windows 发行版或使用官方指南。将 `Files:PdfExecutable` 设为受信任的渲染器**绝对可执行文件路径**，例如 `/opt/venv/bin/weasyprint`。环境应为独立低权限服务账号，安装 Noto Sans CJK SC 或等价中文字体。服务端控制模板，用户只提供被 HTML 转义的数据；没有任意 HTML、网络资源或脚本入口。超时与导出上限分别由 `Files:PdfTimeoutSeconds` 和 `Files:PdfMaxRows` 配置。不配置时 HTTP 503，并不会伪造 PDF。

实际验证：在本地 HTTP 上跑过上传、下载、删除、租户隔离、权限和配额、字典预览与原子回滚、CSV 公式防护、Magicodes XLSX 跨租户独立写入和公式拒绝、WeasyPrint 真实生成含中文字形的 PDF。SDK 集成已编译；未用真实 OSS/COS 线上实例验证。复测：构建 Server 后运行 `python Server/Modules/Files/tests/check.py`；提供渲染器路径时也验证 PDF，未提供时验证失败关闭。

参考：[Magicodes.IE.IO](https://www.nuget.org/packages/Magicodes.IE.IO)、[Alibaba OSS C# SDK](https://www.alibabacloud.com/help/en/oss/developer-reference/quick-start-using-oss-sdk-for-csharp-v1)、[腾讯 COS .NET SDK](https://intl.cloud.tencent.com/document/product/436/30594)、[WeasyPrint 文档](https://doc.courtbouillon.org/weasyprint/)。

## 中断恢复

从部署配置目录运行 `Server files-pending` 可列出未完成文件。停服后运行 `Server files-recover <tenant> <id>`，放弃尚未发布的上传或完成已开始的删除。该命令会删除对应存储对象。对象删除成功或本地对象已确认缺失后，在同一数据库事务中清除元数据、释放配额并记录审计。供应商不可用时修复连接后按原编号重试。Web 进程与维护命令须使用同一配置和数据库路径。完成后重新生成备份清单。
