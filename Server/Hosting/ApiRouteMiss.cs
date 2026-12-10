using Microsoft.AspNetCore.Routing.Template;

namespace ConsoleKit.Hosting;

// 用已注册的 API 路由模板区分路径不存在和 HTTP 方法不匹配。
internal sealed class ApiRouteMiss
{
    /// <summary>注册 API 未匹配路径的处理逻辑，通过路由模板和 HTTP 方法区分 404 与 405。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    internal static void Map(WebApplication app)
    {
        var sources=((IEndpointRouteBuilder)app).DataSources;
        var routes=new Lazy<IndexedRoute[]>(()=>sources.SelectMany(x=>x.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(x=>x.RoutePattern.RawText?.TrimStart('/').StartsWith("api/",StringComparison.OrdinalIgnoreCase)==true)
            .Select(x=>(Endpoint:x,Methods:x.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods))
            .Where(x=>x.Methods is {Count:>0})
            .Select(x=>new IndexedRoute(
                new TemplateMatcher(TemplateParser.Parse(x.Endpoint.RoutePattern.RawText!.TrimStart('/')),new RouteValueDictionary()),
                x.Endpoint.RoutePattern.Parameters.ToDictionary(p=>p.Name,p=>p.ParameterPolicies.Select(y=>y.Content).OfType<string>().ToArray()),
                x.Methods!)).ToArray());
        // 匹配路径模板及其约束；路径允许其他 HTTP 方法时附带 Allow 响应头并返回 405，其余未命中请求返回 404。
        app.Map("/api/{**unknown}",(HttpContext h)=>{
            var requested=h.Request.Method;
            var valid=routes.Value.Where(x=>x.Matches(h.Request.Path)).SelectMany(x=>x.Methods).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(valid.Length==0||valid.Contains(requested,StringComparer.OrdinalIgnoreCase))
                return ApiContract.Error(404,ApiContract.Message(404));
            h.Response.Headers.Allow=string.Join(", ",valid.Order(StringComparer.Ordinal));
            return ApiContract.Error(405,ApiContract.Message(405));
        }).WithMetadata(new ApiRouteMiss()).ExcludeFromDescription();
    }

    /// <summary>保存已索引路由的模板、参数策略和允许的 HTTP 方法。</summary>
    /// <param name="Pattern">路由或输入校验的匹配模式。</param>
    /// <param name="Policies">需用于路由匹配或限流的策略。</param>
    /// <param name="Methods">路由支持的 HTTP 方法集合。</param>
    private sealed record IndexedRoute(TemplateMatcher Pattern,IReadOnlyDictionary<string,string[]> Policies,IReadOnlyList<string> Methods)
    {
        /// <summary>先匹配路径模板，再检查模板参数是否满足已知路由约束。</summary>
        /// <param name="path">待匹配的路径或访问资源地址。</param>
        /// <returns>路径及适用约束均命中此端点时为 true。</returns>
        public bool Matches(PathString path)
        {
            var args=new RouteValueDictionary();
            if(!Pattern.TryMatch(path,args))return false;
            foreach(var (name,policies) in Policies)
            {
                if(!args.TryGetValue(name,out var val))continue;
                var text=Convert.ToString(val,System.Globalization.CultureInfo.InvariantCulture);
                if(policies.Contains("long")&&!long.TryParse(text,out _)||policies.Contains("guid")&&!Guid.TryParse(text,out _))return false;
            }
            return true;
        }
    }
}
