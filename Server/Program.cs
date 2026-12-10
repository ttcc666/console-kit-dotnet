// 按启动参数分流契约导出、维护命令和 Web 服务，再装配对应的模块。
using Microsoft.OpenApi;
using ConsoleKit.Hosting;
using ConsoleKit.Identity;

var builder=AppSettings.Create();
var store=new Store(builder.Configuration,builder.Environment.ContentRootPath);
var oidc=OidcOptions.Read(builder.Configuration);

ConsoleHost.AddHostServices(builder,store);
ModuleComposition.Configure(builder,store,oidc);

var app=builder.Build();
var migrations=ModuleComposition.Migrations();
ModuleComposition.Map(app,store,oidc);
ConsoleKit.Tenancy.TenantOperations.Discover(app);

// 导出命令在内存中装配端点并写出 OpenAPI JSON，完成后直接退出。
if(args.Length==2 && args[0]=="openapi-export")
{
    ConsoleHost.MapShell(app,oidc);
    app.UseRouting();
    app.UseEndpoints(_=>{});
    var provider=app.Services.GetRequiredKeyedService<Microsoft.AspNetCore.OpenApi.IOpenApiDocumentProvider>("v1");
    var document=await provider.GetOpenApiDocumentAsync();
    if(document.Paths.Count==0)throw new InvalidOperationException("OpenAPI export contains no routes.");
    using var writer=File.Create(args[1]);
    await document.SerializeAsync(writer,Microsoft.OpenApi.OpenApiSpecVersion.OpenApi3_0,"json",CancellationToken.None);
    return;
}

if(MaintenanceCommands.TryHandleSchema(args,store,migrations))return;
if(args.Length!=0 && !args[0].StartsWith("--",StringComparison.Ordinal) && args[0] is not ("bootstrap" or "bind-oidc" or "platform-admin" or "files-pending" or "files-recover" or "notify-pending" or "notify-reconcile")){
    Console.Error.WriteLine("Unknown maintenance command.");Environment.ExitCode=2;return;
}
SchemaMigrations.EnsureAtStartup(store,migrations);
if(MaintenanceCommands.TryHandle(args,store,oidc))return;
if(args.FirstOrDefault() is "files-pending" or "files-recover" or "notify-pending" or "notify-reconcile"){
    try{
        if(args[0] is "files-pending" or "files-recover")await ConsoleKit.Files.FileRecovery.Execute(args,app,store);
        else ConsoleKit.Integrations.NotificationIntegrations.Reconcile(args,store);
    }catch(Exception error) when(error is not (OutOfMemoryException or StackOverflowException)){
        Console.Error.WriteLine(error is ArgumentException or InvalidOperationException?error.Message:
            $"Maintenance operation failed ({error.GetType().Name}).");
        Environment.ExitCode=2;
    }
    return;
}

ApiContract.Use(app);
ConsoleHost.UsePipeline(app,store);
ConsoleHost.MapShell(app,oidc);
PublishedPages.VerifyDeployment(app);
using var fileLease=ConsoleKit.Files.FileRecovery.LockHost(store,exclusive:false);
using var releaseLease=app.Lifetime.ApplicationStopped.Register(fileLease.Dispose);
app.Run();

public partial class Program {}
