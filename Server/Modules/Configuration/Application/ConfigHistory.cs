using System.Data.Common;
using System.Security.Claims;
using System.Text.Json;
using static ConsoleKit.Configuration.ConfigHistoryRepository;
using static ConsoleKit.Infrastructure.Persistence.Store;

using ConsoleKit.Tenancy;
using ConsoleKit.Operations;
namespace ConsoleKit.Configuration;

// 保存配置时记录版本快照，回滚也作为一次可审计的配置变更处理。
static partial class ConfigHistory {
    /// <summary>保存一次配置版本的键和值，供变更比较及历史记录复用。</summary>
    /// <param name="Name">供存储或展示的名称。</param>
    /// <param name="Value">要校验或写入的字段值。</param>
    internal sealed record Snapshot(string Name,string Value);
    /// <summary>携带回滚请求所依据的当前版本，用于检测读取后发生的写入。</summary>
    /// <param name="ExpectedVersion">调用方读到的当前版本，用于检测并发变更。</param>
    sealed record ConfigRollbackInput(long? ExpectedVersion);
    /// <summary>描述一条配置历史，包括快照、审计信息和回滚来源版本。</summary>
    /// <param name="Version">操作依据的记录版本。</param>
    /// <param name="Key">当前资源的业务键，按该键精确匹配。</param>
    /// <param name="Value">要校验或写入的字段值。</param>
    /// <param name="At">记录对应事件的 Unix 时间戳，单位秒。</param>
    /// <param name="Actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="Action">持久化到审计或版本记录的动作标识。</param>
    /// <param name="SourceVersion">回滚所引用的历史版本号。</param>
    sealed record HistoryItem(long Version,string Key,string Value,long? At,string? Actor,string Action,long? SourceVersion);

    internal static Func<(long Version,bool ValueChanged)> PrepareSave(DbConnection c,DbTransaction tx,Access access,string id,bool fresh)
    {
        var before=fresh?null:Read(c,tx,access.Tenant,id);
        return ()=>{
            var saved=Read(c,tx,access.Tenant,id)??throw new InvalidOperationException("Saved config record is missing.");
            return (RecordSave(c,tx,access,id,before,saved),before?.Value!=saved.Value);
        };
    }

    /// <summary>判断配置键和值是否允许进入版本历史。</summary>
    /// <param name="name">供存储或展示的名称。</param>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <returns>通过长度、键格式及敏感字段检查时为 true。</returns>
    internal static bool Allowed(string name,string value)
        => ConfigurationRules.CanStore(name,value);


    /// <summary>在调用方事务内追加配置版本。既有数据首次进入历史时先保留基线，相同快照避免重复追加。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="before">变更之前的快照，供比较和冲突判断。</param>
    /// <param name="after">变更之后要记录的快照。</param>
    /// <returns>保存后的最新版本号。</returns>
    internal static long RecordSave(DbConnection c,DbTransaction tx,Access a,string id,Snapshot? before,Snapshot after) {
        long version=Latest(c,tx,a.Tenant,id);
        if(before is not null&&version==0&&Allowed(before.Name,before.Value)) {
            Insert(c,tx,a.Tenant,id,++version,before,null,"baseline",null,null);
        }
        if(before!=after||version==0) {
            Insert(c,tx,a.Tenant,id,++version,after,a.User,before is null?"created":"updated",Now(),null);
        }
        return version;
    }



    /// <summary>从已认证请求提取账号标识。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <returns>NameIdentifier 声明值；缺失时为空字符串。</returns>
    static string UserId(HttpContext h)=>h.User.FindFirstValue(ClaimTypes.NameIdentifier)??"";
}
