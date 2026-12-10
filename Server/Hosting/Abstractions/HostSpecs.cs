using ConsoleKit.Operations;
using ConsoleKit.Tenancy;
using static ConsoleKit.Infrastructure.Foundation.ApiSpec;

namespace ConsoleKit.Hosting;

internal static class HostSpecs
{
    /// <summary>描述工作区导航模块。</summary>
    internal sealed record WorkspaceModule(string Key, string Label, bool Visible, int Order, bool Editable);

    /// <summary>描述租户工作区上下文。</summary>
    internal sealed record WorkspaceContext(bool Owner, WorkspaceModule[] Modules, string[] Grants, string[] AdditionalPages, string[] NodeIds, string[] OperationIds, string[] LegacyOperationIds);

    /// <summary>描述通用业务记录投影。</summary>
    internal sealed record TenantRecord(string Id, string Name, long? EditVersion = null, bool? Owner = null, bool? Active = null, string? Department = null, string? DepartmentName = null, IdName[]? Roles = null, IdName[]? Positions = null, string[]? Grants = null, string? DataScope = null, string[]? DataDepartmentIds = null, Dictionary<string, object?>? Data = null, string? Body = null, long? At = null, int? Seen = null, string? Recipient = null, int? Minutes = null, long? Due = null, int? Enabled = null, string? Last_run = null, string? Last_status = null, long? Last_started = null, long? Last_finished = null, string? Last_error = null, string? Task_type = null, string? Schedule_mode = null, string? Cron = null, string? Time_zone = null, string? Misfire_policy = null, string? Actor = null, string? Outcome = null, string? Module = null, string? Target = null, string? Before = null, string? After = null, AuditChange[]? Changes = null, string[]? NodeIds = null);

    /// <summary>描述通用编辑器选项。</summary>
    internal sealed record RecordOptions(IdName[]? Departments = null, IdName[]? Roles = null, MemberPosition[]? Positions = null, IdName[]? Recipients = null, string[]? TaskTypes = null, string[]? ScheduleModes = null, string[]? MisfirePolicies = null, string[]? TimeZones = null, MenuChoiceDto[]? MenuNodes = null);

    /// <summary>描述通用资源分页。</summary>
    internal sealed record FacetOption(string Id, string Label, int Count);
    internal sealed record MemberFacets(FacetOption[] Status, FacetOption[] Roles);
    internal sealed record ResourcePage(TenantRecord[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, RecordOptions? Options = null, MemberFacets? Facets = null);

    /// <summary>描述资源创建或编辑参数。</summary>
    internal sealed record ResourceWrite(string? Name = null, bool? Active = null, string? Department = null, string[]? RoleIds = null, string[]? PositionIds = null, string[]? Grants = null, string? DataScope = null, string[]? DataDepartmentIds = null, string? Parent = null, string? Group = null, string? Label = null, string? Value = null, bool? Visible = null, int? Order = null, string? Recipient = null, string? Body = null, int? Minutes = null, bool? Enabled = null, string? TaskType = null, string? ScheduleMode = null, string? MisfirePolicy = null, string? TimeZone = null, string? Cron = null, long? EditVersion = null, string[]? NodeIds = null, string[]? RetainedGrants = null);

    /// <summary>描述保存后的标识与版本。</summary>
    internal sealed record ResourceSaved(string Id, long? Version = null);

    internal static readonly Operation GetWorkspaceContext = new("getWorkspaceContext", "Tenancy", Json<WorkspaceContext>(200), null, LegalErrors);
}
