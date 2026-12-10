
namespace ConsoleKit.Hosting;

// 显式构建配置源，使服务和维护命令使用相同的基础配置及本地覆盖文件。
internal static class AppSettings
{
    private const string BaseName="appsettings.json";
    private const string LocalName="appsettings.Local.json";

    /// <summary>用基础配置及本地覆盖文件构建宿主，并显式安装应用所需的服务器和配置源。</summary>
    /// <returns>已加载项目配置、可继续注册服务的宿主构建器。</returns>
    internal static WebApplicationBuilder Create()
    {
        string current=Directory.GetCurrentDirectory();
        string folder=File.Exists(Path.Combine(current,BaseName))?current:AppContext.BaseDirectory;
        var requested=new ConfigurationBuilder().SetBasePath(folder)
            .AddJsonFile(BaseName,optional:false,reloadOnChange:false)
            .AddJsonFile(LocalName,optional:true,reloadOnChange:false).Build();
        if(requested.RequireValue<int>("Files:ImportMaxRows") is <1 or >1000)
            throw new InvalidOperationException("Files:ImportMaxRows must be between 1 and 1000.");
        var profile=requested.Require("Hosting:Environment");
        if(profile is not ("Development" or "Production" or "Staging"))
            throw new InvalidOperationException("Hosting:Environment must be Development, Staging or Production.");
        string webRoot=Path.GetFullPath(requested.Require("Hosting:WebRoot"),folder);
        string relativeWeb=Path.GetRelativePath(folder,webRoot);
        if(relativeWeb=="."||relativeWeb==".."||relativeWeb.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal)||Path.IsPathRooted(relativeWeb))
            throw new InvalidOperationException("Hosting:WebRoot must be a dedicated subdirectory, never the appsettings directory.");
        if(Directory.Exists(webRoot)&&new DirectoryInfo(webRoot).LinkTarget is not null)
            throw new InvalidOperationException("Hosting:WebRoot cannot be a symbolic link.");
        var builder=WebApplication.CreateEmptyBuilder(new WebApplicationOptions{
            ApplicationName=typeof(AppSettings).Assembly.GetName().Name,
            Args=[],
            ContentRootPath=folder,
            WebRootPath=webRoot,
            EnvironmentName=profile
        });
        // Do not leave ASPNETCORE_*, DOTNET_*, user secrets, in-memory SDK defaults,
        // or command line flags in this application's configuration pipeline.
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(folder)
            .AddJsonFile(BaseName,optional:false,reloadOnChange:false)
            .AddJsonFile(LocalName,optional:true,reloadOnChange:false);
        // Empty builder starts with no conventional JSON/environment sources or
        // implicit server. Register just the hosting pieces this app uses.
        builder.Services.AddLogging();
        builder.Services.AddRouting();
        builder.Services.AddHostFiltering(options=>{
            foreach(var host in builder.Configuration.Require("AllowedHosts").Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
                options.AllowedHosts.Add(host);
        });
        builder.WebHost.UseSetting("preventHostingStartup","true");
        builder.WebHost.UseKestrel();
        builder.WebHost.ConfigureKestrel((_,server)=>{
            var endpoints=builder.Configuration.GetSection("Kestrel:Endpoints");
            if(!endpoints.GetChildren().Any())
                throw new InvalidOperationException("Kestrel:Endpoints must be declared in appsettings.");
            server.Configure(builder.Configuration.GetSection("Kestrel"),reloadOnChange:false);
        });
        return builder;
    }
}
