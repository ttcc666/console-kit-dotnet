using System.Text.RegularExpressions;

namespace ConsoleKit.Files;

// 定义文件资产的对象键和公开字段，使存储路径与用户提供的文件名分离。
/// <summary>描述一个租户文件从上传到可用、失败或删除的元数据。</summary>
/// <param name="Tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
/// <param name="Id">要操作的记录在当前资源范围内的标识。</param>
/// <param name="Provider">保存此对象的文件存储提供程序名称，供后续下载和删除选择后端。</param>
/// <param name="Name">客户端展示的文件名，独立于实际存储对象键。</param>
/// <param name="Size">文件内容的字节数。</param>
/// <param name="Created">上传资产记录的创建时间，以 Unix 秒表示。</param>
/// <param name="Actor">创建该文件资产的账号标识，供归属和可见范围检查使用。</param>
/// <param name="State">资产的持久化状态。列表和常规下载查询要求状态为 ready。</param>
public sealed record FileAsset(string Tenant,string Id,string Provider,string Name,long Size,long Created,string Actor,string State){
    /// <summary>根据租户和业务 ID 生成存储对象键，独立于上传时的显示名。</summary>
    /// <value>由租户标识与文件 ID 组成的对象键。</value>
    public string ObjectKey => "consolekit/"+Tenant+"/"+Id;
    /// <summary>投影供客户端展示的文件元数据，不暴露内部存储键。</summary>
    /// <returns>供客户端显示和下载使用的资产信息。</returns>
    public object Public()=>new{id=Id,name=Name,provider=Provider,size=Size,createdAt=Created};
}

static partial class FileRules {
    /// <summary>提供校验文件租户路径片段的正则表达式。</summary>
    /// <returns>校验租户标识的正则。</returns>
    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{0,39}$",RegexOptions.CultureInvariant)]
    private static partial Regex TenantId();
    /// <summary>检查租户标识能否作为文件存储路径片段。</summary>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <returns>租户标识符合存储路径片段格式时为 true。</returns>
    public static bool ValidTenant(string tenant)=>TenantId().IsMatch(tenant);
    /// <summary>按实体 ID 规范检查文件标识。</summary>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>文件 ID 符合实体标识格式时为 true。</returns>
    public static bool ValidId(string id)=>ConsoleKit.Infrastructure.Foundation.SnowflakeId.IsEntityId(id);
    /// <summary>丢弃文件名前的目录，检查显示名长度及控制字符。</summary>
    /// <param name="input">本次操作需要解析的原始字段。</param>
    /// <returns>可展示的末段名称；非法名称返回 null。</returns>
    public static string? Name(string input){
        var display=input.Replace('\\','/').Split('/').Last().Trim();
        if(display.Length is <1 or >150||display is "." or ".."||display.Any(char.IsControl))return null;
        return display;
    }
}
