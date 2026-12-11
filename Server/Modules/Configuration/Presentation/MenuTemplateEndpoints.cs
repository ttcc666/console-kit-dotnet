using ConsoleKit.Hosting;
using ConsoleKit.Operations;
using ConsoleKit.Tenancy;
using static ConsoleKit.Hosting.EndpointTransactions;

namespace ConsoleKit.Configuration;

internal static class MenuTemplateEndpoints
{
    internal sealed record PublishInput(string Version);
    internal static void Map(WebApplication app,Store store)
    {
        var group=app.MapGroup("/api/platform/tenant-menu-template").RequireAuthorization();
        group.MapGet("/preview",(HttpContext h)=>
            WithPlatform(h,(c,tx,_)=>{
                using var scopedTx=c.BeginTransaction();
                Store.Lock(c,scopedTx,SharedLocks.MenuPublication);
                return TypedResults.Ok(MenuTemplates.Prepare(c,scopedTx));
            },store))
            .WithMetadata(new PermissionResourceMetadata("platform","platform-admin","@platform-admin"),
                new Operation("previewTenantMenuTemplate","Configuration",ApiSpec.Json<MenuTemplates.Preview>(),null,ApiSpec.LegalErrors));

        group.MapPost("/publish",(HttpContext h,PublishInput input)=>
            WithPlatformWrite(h,(c,tx,uid)=>{
                var preview=MenuTemplates.Prepare(c,tx);
                if(preview.Version!=input.Version)return ApiContract.Error(409,"模板或租户已发生变化，请重新预览。","configuration.template_preview_stale");
                if(preview.Tenants.Any(t=>t.Conflicts.Length>0))return ApiContract.Error(409,"请先解决预览中的冲突。","configuration.template_preview_conflicts");
                MenuTemplates.Prepare(c,tx,uid);
                AuditContract.Track(c,tx,null,uid,"tenant_menu_template.publish",preview.Version,null,preview.Tenants);
                return TypedResults.Ok(preview);
            },store,lockKey:SharedLocks.MenuPublication,requireFreshMfa:true))
            .WithMetadata(new PermissionResourceMetadata("platform","platform-admin","@platform-admin","@mfa-recent"),
                new Operation("publishTenantMenuTemplate","Configuration",ApiSpec.Json<MenuTemplates.Preview>(),typeof(PublishInput),ApiSpec.LegalErrors));
    }
}
