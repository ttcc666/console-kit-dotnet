using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 将语言偏好、语言覆盖和模板操作映射到相应的内容服务。
static partial class ContentStudio {
    /// <summary>注册公共语言目录、账号语言偏好及租户语言覆盖与模板管理端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    internal static void Map(WebApplication app,Store store) {
        // GET /api/localization：查询公共语言目录与基础译文。
        // 处理器输入：locale — 语言代码，例如 zh-CN 或 en-US。
        app.MapGet("/api/localization",(string? locale)=>ContentStudio.PublicLocale(locale))
            .WithMetadata(ConfigurationSpecs.GetLocalization);
        var preferences=app.MapGroup("/api/profile").RequireAuthorization();
        // GET /locale：读取当前账号保存的界面语言偏好。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文。
        preferences.MapGet("/locale",(HttpContext h)=>ContentStudio.GetLocale(store,h))
            .WithMetadata(ConfigurationSpecs.GetProfileLocale);
        // PUT /locale：验证提交的语言代码并保存当前账号的界面语言偏好。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；body — 待提交或展示的正文。
        preferences.MapPut("/locale",(HttpContext h,LocaleInput body)=>ContentStudio.SetLocale(store,h,body))
            .WithMetadata(ConfigurationSpecs.SetProfileLocale);
        var group=app.MapGroup("/api/t/{tenant}").RequireAuthorization();
        // GET /localization：读取叠加了当前租户覆盖项的译文。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；locale — 语言代码，例如 zh-CN 或 en-US。
        group.MapGet("/localization",(HttpContext h,string tenant,string? locale)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.TenantLocale(c,tx,a,h,tenant,locale),store))
            .WithMetadata(ConfigurationSpecs.GetTenantLocalization);
        // GET /localization/overrides：查询当前租户可以管理的语言覆盖记录。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；locale — 语言代码，例如 zh-CN 或 en-US；query — 页码、每页条数、搜索词及适用的时间区间。
        group.MapGet("/localization/overrides",(HttpContext h,string tenant,string? locale,[AsParameters] PageQuery query)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.ListOverrides(c,tx,a,h,tenant,locale,query),store))
            .WithMetadata(ConfigurationSpecs.ListLocaleOverrides, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:read"));
        // PUT /localization/overrides：新增或更新给定语言及键的租户译文。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；body — 待提交或展示的正文；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPut("/localization/overrides",(HttpContext h,string tenant,OverrideInput body,SnowflakeId ids)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.SetOverride(c,tx,a,h,tenant,body,ids),store,true))
            .WithMetadata(ConfigurationSpecs.SaveLocaleOverride, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:write"));
        // DELETE /localization/overrides/{locale}/{key}：删除给定语言和键的租户覆盖项。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；locale — 语言代码，例如 zh-CN 或 en-US；key — 当前资源的业务键，按该键精确匹配。
        group.MapDelete("/localization/overrides/{locale}/{key}",(HttpContext h,string tenant,string locale,string key)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.DeleteOverride(c,tx,a,h,tenant,locale,key),store,true))
            .WithMetadata(ConfigurationSpecs.DeleteLocaleOverride, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:write"));
        // GET /templates：分页查询当前租户的内容模板。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；query — 页码、每页条数、搜索词及适用的时间区间。
        group.MapGet("/templates",(HttpContext h,string tenant,[AsParameters] PageQuery query)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.ListTemplates(c,tx,a,h,tenant,query),store))
            .WithMetadata(ConfigurationSpecs.ListTemplates, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:read"));
        // POST /templates：校验并创建模板及其初始版本。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；input — 本次操作需要解析的原始字段；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPost("/templates",(HttpContext h,string tenant,TemplateInput input,SnowflakeId ids)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.CreateTemplate(c,tx,a,h,tenant,input,ids),store,true))
            .WithMetadata(ConfigurationSpecs.CreateTemplate, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:write"));
        // GET /templates/{id}：读取指定模板的详情。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识。
        group.MapGet("/templates/{id}",(HttpContext h,string tenant,string id)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.GetTemplate(c,tx,a,h,tenant,id),store))
            .WithMetadata(ConfigurationSpecs.GetTemplate, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:read"));
        // PUT /templates/{id}：以期望版本为前提更新模板内容。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；input — 本次操作需要解析的原始字段；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPut("/templates/{id}",(HttpContext h,string tenant,string id,TemplateInput input,SnowflakeId ids)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.EditTemplate(c,tx,a,h,tenant,id,input,ids),store,true))
            .WithMetadata(ConfigurationSpecs.UpdateTemplate, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:write"));
        // GET /templates/{id}/versions：查询模板的历史修订。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；query — 页码、每页条数、搜索词及适用的时间区间。
        group.MapGet("/templates/{id}/versions",(HttpContext h,string tenant,string id,[AsParameters] PageQuery query)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.ListVersions(c,tx,a,h,tenant,id,query),store))
            .WithMetadata(ConfigurationSpecs.ListTemplateVersions, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:read"));
        // POST /templates/{id}/rollback：根据选定修订恢复模板内容并创建新版本。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；input — 本次操作需要解析的原始字段；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPost("/templates/{id}/rollback",(HttpContext h,string tenant,string id,TemplateRollbackInput input,SnowflakeId ids)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.RollbackTemplate(c,tx,a,h,tenant,id,input,ids),store,true))
            .WithMetadata(ConfigurationSpecs.RollbackTemplate, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:write"));
        // POST /templates/preview：用输入变量渲染模板预览。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；input — 本次操作需要解析的原始字段。
        group.MapPost("/templates/preview",(HttpContext h,string tenant,PreviewInput input)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>ContentStudio.PreviewTemplate(c,tx,a,h,tenant,input),store))
            .WithMetadata(ConfigurationSpecs.PreviewTemplate, new ConsoleKit.Tenancy.PermissionResourceMetadata("config","tenant-permission","config:read"));
    }

}
