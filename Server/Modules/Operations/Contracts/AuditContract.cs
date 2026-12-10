using System.Data.Common;

namespace ConsoleKit.Operations;

internal interface IAuditWriter
{
    void Track(
        DbConnection connection,
        DbTransaction transaction,
        string? tenant,
        string? actor,
        string action,
        string? target,
        object? before,
        object? after);

    void Log(
        DbConnection connection,
        DbTransaction? transaction,
        string? tenant,
        string? actor,
        string action,
        string? target);
}

// 向其他模块暴露结构化审计追踪契约，避免跨模块直接引用运维基础设施仓储。
internal static class AuditContract
{
    private static IAuditWriter? _writer;

    internal static void Register(IAuditWriter writer) => _writer = writer;

    internal static void Track(
        DbConnection connection,
        DbTransaction transaction,
        string? tenant,
        string? actor,
        string action,
        string? target = null,
        object? before = null,
        object? after = null)
    {
        var writer = _writer ?? throw new InvalidOperationException("AuditContract writer has not been registered.");
        writer.Track(connection, transaction, tenant, actor, action, target, before, after);
    }

    public static void Audit(
        DbConnection connection,
        DbTransaction? transaction,
        string? tenant,
        string? actor,
        string action,
        string? target = null)
    {
        var writer = _writer ?? throw new InvalidOperationException("AuditContract writer has not been registered.");
        writer.Log(connection, transaction, tenant, actor, action, target);
    }
}

/// <summary>描述审计字段变更。</summary>
public sealed record AuditChange(string Field, object? Before, object? After);
