using System.Text.Json;
using ConsoleKit.Hosting;
using ConsoleKit.Operations;
using ConsoleKit.Tenancy;
using static ConsoleKit.Configuration.ConfigHistoryRepository;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 把配置历史的查询和回滚请求交给版本管理流程。
static partial class ConfigHistory {
    /// <summary>在需登录的配置历史路由组中注册历史版本读取与回滚操作。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="db">为配置历史路由提供数据库访问的应用 Store。</param>
    public static void Map(WebApplication app,Store db) {
        var group=app.MapGroup("/api/t/{tenant}/config/{id}/history").RequireAuthorization();
        // GET 当前路由组根路径：分页读取给定配置项的版本历史。
        group.MapGet("",(HttpContext h,string tenant,string id,[AsParameters] PageQuery query)=>
            With(h,tenant,(c,_,_)=>{
                var before=Read(c,null,tenant,id);
                if(before is null)return Results.NotFound();
                if(ApiContract.ValidatePage(query) is { } invalid)return invalid;
                var term=query.Term;
                var rows=ConfigHistoryRepository.Page(c,tenant,id,query);
                long latest=Latest(c,null,tenant,id);
                var actorIds=rows.Select(r=>r.actor).OfType<string>().Distinct().ToArray();
                var actors=actorIds.Length==0?new Dictionary<string,string>():
                    ReadEmails(c,null,actorIds);
                var items=rows.Select(row=>{
                    string key=row.name,value=row.value;
                    if(!Allowed(key,value))value="[历史值已隐藏]";
                    return new HistoryItem(row.version,key,value,row.at,row.actor is null?null:actors.GetValueOrDefault(row.actor),
                        row.action,row.source_version);
                }).ToList();
                if(latest==0&&Allowed(before.Name,before.Value)){
                    latest=1;
                    if(query.Number==1&&!query.From.HasValue&&!query.To.HasValue&&(term.Length==0||before.Name.Contains(term,StringComparison.OrdinalIgnoreCase)||"baseline".Contains(term,StringComparison.Ordinal)))items.Add(new(1,before.Name,before.Value,null,null,"baseline",null));
                }
                return ApiContract.Page(items,query,new{currentVersion=latest});
            },db))
            .WithMetadata(ConfigurationSpecs.ListConfigHistory, new PermissionResourceMetadata("config","tenant-permission","config:read"));
        // POST /{version:long}/rollback：校验期望版本后从选定历史版本恢复配置并记录回滚。
        group.MapPost("/{version:long}/rollback",(HttpContext h,string tenant,string id,long version,ConfigRollbackInput body)=>
            WithWrite(h,tenant,(c,tx,a)=>{
                var before=Read(c,tx,tenant,id);
                if(before is null)return Results.NotFound();
                long latest=Latest(c,tx,tenant,id);
                var decision=ConfigurationRules.PlanRollback(latest,version,body.ExpectedVersion);
                switch(decision)
                {
                    case RollbackDecision.InvalidVersion:
                        return ApiContract.Error(400,"需要有效的目标版本和当前版本。","configuration.invalid_rollback_versions");
                    case RollbackDecision.NoHistory:
                        return ApiContract.Error(409,"此配置还没有可回滚的历史版本。","configuration.no_rollback_history");
                    case RollbackDecision.CurrentChanged:
                        return ApiContract.Error(412,"配置已更新。请刷新历史后再回滚。","version_conflict",currentVersion:latest);
                    case RollbackDecision.AlreadyCurrent:
                        return ApiContract.Error(409,"所选版本已是当前版本。","configuration.rollback_already_current",currentVersion:latest);
                }
                var row=ConfigHistoryRepository.Version(c,tx,tenant,id,version);
                if(row is null)return Results.NotFound();
                var restored=new Snapshot(row.name,row.value);
                if(!Allowed(restored.Name,restored.Value))
                    return ApiContract.Error(409,"此历史配置不符合当前的非机密配置要求，不能回滚。","configuration.rollback_non_secret_violation");
                if(ConfigurationRepository.UpdateConfig(c,tx,tenant,id,restored.Name,restored.Value)!=1)return Results.NotFound();
                var next=ConfigurationRules.NextVersion(latest);
                Insert(c,tx,tenant,id,next,restored,a.User,"rollback",Now(),version);
                ResourceRevision.Advance(c,tx,tenant,"config",id,a.User);
                AuditContract.Track(c,tx,tenant,a.User,"config.rollback",id,
                    new{key=before.Name,version=latest},
                    new{key=restored.Name,version=next,sourceVersion=version,valueChanged=before.Value!=restored.Value});
                return TypedResults.Ok(new IdVersion(id,next));
            },db,lockScope:"config",uniqueConflictMessage:"无法回滚：原配置键可能已被其他配置占用。"))
            .WithMetadata(ConfigurationSpecs.RollbackConfig, new PermissionResourceMetadata("config","tenant-permission","config:write"));
    }
}
