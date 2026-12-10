using System.Data.Common;
using System.Globalization;
using System.IO.Compression;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using ConsoleKit.Configuration;
using Magicodes.IE.IO;
using Microsoft.VisualBasic.FileIO;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Files;

// 注册各数据格式的导出、预检及批次提交入口。
static partial class TransferCenter {
    /// <summary>在需登录的租户数据传输路由组中注册导出、预检、错误下载、取消与提交操作。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    internal static void Map(WebApplication app,Store store) {
        var group=app.MapGroup("/api/t/{tenant}/transfers").RequireAuthorization();
        // GET 当前路由组根路径：查询当前用户的传输历史。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；query — 页码、每页条数、搜索词及适用的时间区间。
        group.MapGet("",(HttpContext h,string tenant,[AsParameters] PageQuery query)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>TransferCenter.ListBatches(store,c,tx,a,h,tenant,query),store))
            .WithMetadata(FilesSpecs.ListTransfers, new ConsoleKit.Tenancy.PermissionResourceMetadata("transfers","tenant-permission","config:read","dictionary:read"));
        // GET /{provider}/export/{format}：导出选定资源和格式。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；provider — 在当前上下文中选择数据或存储后端的名称；format — 请求导出或读取的文件格式。
        group.MapGet("/{provider}/export/{format}",(HttpContext h,string tenant,string provider,string format)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>TransferCenter.ExportBatch(store,c,tx,a,h,tenant,provider,format),store))
            .WithMetadata(FilesSpecs.ExportTransfer, new ConsoleKit.Tenancy.PermissionResourceMetadata("transfers","tenant-permission","config:read","dictionary:read"));
        // POST /{provider}/preview：解析上传文件并创建预检。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；provider — 在当前上下文中选择数据或存储后端的名称；replace — 是否允许预检中已有记录参与覆盖；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPost("/{provider}/preview",(HttpContext h,string tenant,string provider,bool? replace,SnowflakeId ids)=>Preview(h,tenant,provider,replace==true,store,ids))
            .WithMetadata(FilesSpecs.PreviewTransfer, new ConsoleKit.Tenancy.PermissionResourceMetadata("transfers","tenant-permission","config:write","dictionary:write"))
            .Accepts<Dictionary<string,object>>("multipart/form-data");
        // GET /batches/{id}：读取指定预检批次。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识。
        group.MapGet("/batches/{id}",(HttpContext h,string tenant,string id)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>TransferCenter.GetBatch(store,c,tx,a,h,tenant,id),store))
            .WithMetadata(FilesSpecs.GetTransferBatch, new ConsoleKit.Tenancy.PermissionResourceMetadata("transfers","tenant-permission","config:read","dictionary:read"));
        // GET /batches/{id}/errors.csv：下载该批次的错误行。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识。
        group.MapGet("/batches/{id}/errors.csv",(HttpContext h,string tenant,string id)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>TransferCenter.GetErrors(store,c,tx,a,h,tenant,id),store))
            .WithMetadata(FilesSpecs.DownloadTransferErrors, new ConsoleKit.Tenancy.PermissionResourceMetadata("transfers","tenant-permission","config:read","dictionary:read"));
        // POST /batches/{id}/cancel：取消未提交批次。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识。
        group.MapPost("/batches/{id}/cancel",(HttpContext h,string tenant,string id)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>TransferCenter.CancelBatch(store,c,tx,a,h,tenant,id),store,true))
            .WithMetadata(FilesSpecs.CancelTransfer, new ConsoleKit.Tenancy.PermissionResourceMetadata("transfers","tenant-permission","config:write","dictionary:write"));
        // POST /batches/{id}/commit：校验基线后提交批次。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPost("/batches/{id}/commit",(HttpContext h,string tenant,string id,SnowflakeId ids)=>EndpointTransactions.With(h,tenant,(c,tx,a)=>TransferCenter.CommitBatch(store,c,tx,a,h,tenant,id,ids),store,true))
            .WithMetadata(FilesSpecs.CommitTransfer, new ConsoleKit.Tenancy.PermissionResourceMetadata("transfers","tenant-permission","config:write","dictionary:write"));
    }

}
