using System.Text.RegularExpressions;
using ConsoleKit.Integrations;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace ConsoleKit.Hosting;

// 补全 IResult 和动态 JSON 在 OpenAPI 中无法自动推断的请求、响应及错误类型。
internal static class OpenApiContract
{
    /// <summary>注册 OpenAPI 生成服务和操作转换器。</summary>
    internal static void Configure(WebApplicationBuilder b)
    {
        b.Services.AddOpenApi("v1", options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
            options.ShouldInclude = description =>
                description.RelativePath?.StartsWith("api/", StringComparison.Ordinal) == true ||
                description.RelativePath == "healthz" ||
                description.RelativePath == "webhooks/wechat-pay" ||
                description.RelativePath == "auth/wechat/callback";
            options.AddOperationTransformer(Describe);
            options.AddDocumentTransformer((document, context, _) =>
            {
                document.Tags = new HashSet<OpenApiTag>(context.ApplicationServices
                    .GetRequiredService<Microsoft.AspNetCore.Mvc.ApiExplorer.IApiDescriptionGroupCollectionProvider>()
                    .ApiDescriptionGroups.Items.SelectMany(g => g.Items)
                    .SelectMany(d => d.ActionDescriptor.EndpointMetadata.OfType<Operation>()).Select(spec => spec.Module)
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(x => new OpenApiTag { Name = x }));
                document.Info = new OpenApiInfo
                {
                    Title = "Console Kit API",
                    Version = "v1",
                    Description = "ASP.NET Core management foundation. Mutating /api calls require the authenticated cookie (when applicable) and X-CSRF-TOKEN from GET /api/csrf. MFA and tenant authorization still apply. All pageable administrative collections use page, pageSize and q, with items/page/pageSize/total/totalPages/hasNext responses. API errors carry HTTP status, a stable code, a human-readable error, traceId and field errors. Provider webhooks and downloads use their own protocol."
                };
                return Task.CompletedTask;
            });
        });
    }

    /// <summary>根据端点元数据补充请求体、响应、状态和约束，供客户端生成器读取。</summary>
    internal static async Task Describe(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        var endpoint = context.Description;
        var path = Regex.Replace("/" + endpoint.RelativePath?.Trim('/'), @"\{([^}:]+):[^}]+\}", "{$1}");
        var method = endpoint.HttpMethod!;
        if (endpoint.ActionDescriptor.EndpointMetadata.OfType<Operation>().SingleOrDefault() is not { } spec)
            throw new InvalidOperationException($"Missing API contract for {method} {path}.");

        operation.OperationId = spec.Id;
        operation.Tags = new HashSet<OpenApiTagReference> { new(spec.Module, context.Document) };
        var responses = new OpenApiResponses();
        var success = spec.Success;
        responses[success.Status.ToString()] = await Response(success.Status, success.Body, success.Media);
        if (spec.Id == "health") responses["503"] = await Response(503, success.Body, []);
        foreach (var status in spec.Errors.Distinct())
        {
            var failure = path.StartsWith("/api/", StringComparison.Ordinal) ? typeof(ApiProblem) :
                spec.Id == "receiveWeChatPay" && status is 400 or 409 or 422 ? typeof(IntegrationsSpecs.WeChatPayError) : null;
            responses[status.ToString()] = await Response(status, failure, []);
        }
        operation.Responses = responses;

        if (spec.Body is not null)
        {
            var multipart = spec.Body == typeof(Multipart) || spec.Body == typeof(TransferUpload);
            IOpenApiSchema body = multipart
                ? new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Required = new HashSet<string> { "file" },
                    Properties = spec.Body == typeof(Multipart)
                        ? new Dictionary<string, IOpenApiSchema> { { "file", Binary() }, { "provider", new OpenApiSchema { Type = JsonSchemaType.String } } }
                        : new Dictionary<string, IOpenApiSchema>
                        {
                            { "file", Binary() },
                            { "literalQuotes", new OpenApiSchema { Type = JsonSchemaType.String, Description = "Set to on to preserve ambiguous leading quotes in legacy CSV files." } }
                        }
                }
                : await context.GetOrCreateSchemaAsync(spec.Body, null, ct);
            if (method == "PUT" && spec.Body == typeof(HostSpecs.ResourceWrite) && body is OpenApiSchema update)
            {
                update.Required ??= new HashSet<string>();
                update.Required.Add("editVersion");
                if (update.Properties?.TryGetValue("editVersion", out var property) == true && property is OpenApiSchema revision)
                {
                    revision.Type = JsonSchemaType.Integer;
                    revision.AnyOf = null;
                    revision.Pattern = null;
                }
            }
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    [multipart ? "multipart/form-data" : "application/json"] = new() { Schema = body }
                }
            };
        }
        if (path.StartsWith("/api/", StringComparison.Ordinal) && method is not ("GET" or "HEAD"))
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "X-CSRF-TOKEN",
                In = ParameterLocation.Header,
                Required = true,
                Description = "Token from GET /api/csrf; inserted by the shared browser transport.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }
        if (spec.Id == "callbackWeChatOAuth")
        {
            operation.Parameters ??= [];
            foreach (var name in new[] { "code", "state" })
                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = name,
                    In = ParameterLocation.Query,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String }
                });
        }
        if (spec.Id == "receiveWeChatPay")
        {
            operation.Parameters ??= [];
            foreach (var name in new[] { "Wechatpay-Timestamp", "Wechatpay-Nonce", "Wechatpay-Serial", "Wechatpay-Signature" })
                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = name,
                    In = ParameterLocation.Header,
                    Required = true,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String }
                });
        }
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
            if (parameter.In == ParameterLocation.Path && parameter.Name == "id")
                parameter.Schema = new OpenApiSchema { Type = JsonSchemaType.String };

        async Task<OpenApiResponse> Response(int status, Type? type, string[] media)
        {
            var result = new OpenApiResponse { Description = Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status) };
            if (type is not null)
            {
                var schemas = (context.Document!.Components ??= new OpenApiComponents()).Schemas ??=
                    new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
                var component = type.IsGenericType ? "Paged" + type.GetGenericArguments()[0].Name.Split('`')[0] : type.Name;
                component = "Response" + component;
                if (!schemas.ContainsKey(component))
                {
                    var schema = await context.GetOrCreateSchemaAsync(type, null, ct);
                    NormalizeResponseNumbers(schema);
                    schemas[component] = schema;
                }
                result.Content = new Dictionary<string, OpenApiMediaType>
                {
                    { "application/json", new() { Schema = new OpenApiSchemaReference(component, context.Document) } }
                };
            }
            else if (media.Length > 0)
                result.Content = media.ToDictionary(value => value, value => new OpenApiMediaType { Schema = Binary() });
            if (status is 201 or 302 || media.Length > 0) result.Headers = new Dictionary<string, IOpenApiHeader> { { media.Length > 0 ? "Content-Disposition" : "Location", new OpenApiHeader { Schema = new OpenApiSchema { Type = JsonSchemaType.String } } } };
            return result;
        }
    }

    private static void NormalizeResponseNumbers(IOpenApiSchema? value)
    {
        if (value is not OpenApiSchema schema) return;
        if (schema.Format is "int32" or "int64" or "float" or "double" or "decimal")
        {
            var numeric = schema.Format is "int32" or "int64" ? JsonSchemaType.Integer : JsonSchemaType.Number;
            bool nullable = schema.Type?.HasFlag(JsonSchemaType.Null) == true ||
                schema.AnyOf?.Any(x => x.Type?.HasFlag(JsonSchemaType.Null) == true) == true;
            schema.Type = numeric | (nullable ? JsonSchemaType.Null : 0);
            schema.AnyOf = null;
            schema.Pattern = null;
        }
        if (schema.Properties is not null) foreach (var property in schema.Properties.Values) NormalizeResponseNumbers(property);
        NormalizeResponseNumbers(schema.Items);
        NormalizeResponseNumbers(schema.AdditionalProperties);
        foreach (var sub in schema.OneOf ?? []) NormalizeResponseNumbers(sub);
        foreach (var sub in schema.AllOf ?? []) NormalizeResponseNumbers(sub);
        foreach (var sub in schema.AnyOf ?? []) NormalizeResponseNumbers(sub);
    }

    private static OpenApiSchema Binary() => new() { Type = JsonSchemaType.String, Format = "binary" };
}
