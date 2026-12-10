namespace ConsoleKit.Infrastructure.Foundation;

// 共享的 OpenAPI 操作元数据结构及跨模块基础响应模型。
/// <summary>描述一个状态码对应的响应体和媒体类型。</summary>
/// <param name="Status">HTTP 状态码或记录的业务状态。</param>
/// <param name="Body">该状态码对应的响应模型类型。</param>
/// <param name="Media">响应使用的媒体类型。</param>
internal sealed record Outcome(int Status, Type? Body = null, params string[] Media);

/// <summary>描述操作所属模块、成功响应、请求体以及公开的错误状态。</summary>
/// <param name="Id">本次操作定位的业务标识。</param>
/// <param name="Module">权限或操作所属的模块键。</param>
/// <param name="Success">操作成功时的响应契约。</param>
/// <param name="Body">描述操作请求体的模型类型。</param>
/// <param name="Errors">字段级错误或当前检查累计的诊断集合。</param>
internal sealed record Operation(string Id, string Module, Outcome Success, Type? Body = null, params int[] Errors);

/// <summary>描述包含文件和可选存储后端的 multipart 请求。</summary>
/// <param name="File">从 multipart 表单读取的上传文件。</param>
/// <param name="Provider">存储后端标识或注入的数据保护服务。</param>
internal sealed record Multipart(IFormFile File, string? Provider);

/// <summary>描述包含文件及旧 CSV 引号处理选项的预检表单。</summary>
/// <param name="File">从 multipart 表单读取的上传文件。</param>
/// <param name="LiteralQuotes">表单是否明确要求保留旧 CSV 中的原始前导单引号。</param>
internal sealed record TransferUpload(IFormFile File, string? LiteralQuotes);

// Foundation response contracts. Names reflect the existing JSON wire spelling.
/// <summary>描述 CSRF 与客户端登录能力。</summary>
internal sealed record Csrf(string? Token, bool Oidc, int PasswordMinLength, int PasswordMaxLength, int HeartbeatSeconds, bool WechatOAuth);

/// <summary>描述资源标识。</summary>
internal sealed record IdResult(string Id);

/// <summary>描述资源标识和当前版本。</summary>
internal sealed record IdVersion(string Id, long Version);

/// <summary>描述键及显示标签。</summary>
internal sealed record KeyLabel(string Key, string Label);

/// <summary>描述标识和名称。</summary>
internal sealed record IdName(string Id, string Name);

/// <summary>描述已加入的租户。</summary>
internal sealed record Joined(string Tenant, string? State = null);

/// <summary>描述操作状态。</summary>
internal sealed record StatusResult(string Status);

/// <summary>描述跳转地址。</summary>
internal sealed record UrlResult(string Url);

internal sealed record CountResult(int Updated);

internal sealed record IdNameList(IdName[] Items);

internal static class ApiSpec
{
    internal static readonly int[] LegalErrors = [400, 401, 403, 404, 409, 412, 413, 415, 428, 429, 500, 503];

    /// <summary>描述返回指定 JSON 模型的成功响应。</summary>
    internal static Outcome Json<T>(int status = 200) => new(status, typeof(T));

    /// <summary>描述无响应体的指定状态码。</summary>
    internal static Outcome Empty(int status = 204) => new(status);

    /// <summary>描述以给定媒体类型提供文件内容的响应。</summary>
    internal static Outcome File(params string[] media) => new(200, null, media);

    internal static readonly Operation GetCsrf = new("getCsrf", "Foundation", Json<Csrf>(200), null, LegalErrors);
}
