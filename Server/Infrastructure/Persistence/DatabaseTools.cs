using Microsoft.Data.Sqlite;
using System.Data.Common;
using System.Text.RegularExpressions;
using static ConsoleKit.Infrastructure.Persistence.Store;


namespace ConsoleKit.Infrastructure.Persistence;

// 先在目标目录制作并清理 SQLite 快照，通过校验后再发布备份文件。
static partial class DatabaseTools
{
    internal static readonly string[] EphemeralTables = ["mfa_pending", "mfa_attempts", "auth_sessions"];

    /// <summary>在同一目录制作独立 SQLite 快照，删除临时认证记录并校验后无覆盖发布；失败时清理暂存文件。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="requestedFile">发布快照时使用的最终目标文件路径。</param>
    /// <exception cref="System.IO.IOException">目标已存在或备份的完整性检查失败。</exception>
    public static void Backup(Store store, string requestedFile)
    {
        if (store.IsPostgres)
            throw new InvalidOperationException("Use ops/db-backup.sh with the PostgreSQL client tools to create a PostgreSQL backup.");
        var dst = Path.GetFullPath(requestedFile);
        if (dst.Equals(store.Path, StringComparison.OrdinalIgnoreCase) || File.Exists(dst))
            throw new IOException("Refusing to overwrite a file.");
        using var source = (SqliteConnection)store.Open();
        var staged = Path.Combine(Path.GetDirectoryName(dst)!, $".consolekit-backup-{Guid.NewGuid():N}.tmp");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (new FileStream(staged, options)) { }
        try
        {
            using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = staged, Pooling = false }.ToString());
            target.Open();
            source.BackupDatabase(target);
            Run(target, null, "PRAGMA journal_mode=DELETE");
            // A restore must not reactivate browser tickets or pending MFA flows.
            using (var cleanup = target.BeginTransaction())
            {
                foreach (var table in EphemeralTables)
                    if (Rows(target, cleanup, "SELECT name FROM sqlite_master WHERE type='table' AND name=$0", table).Count > 0)
                        Run(target, cleanup, $"DELETE FROM {Ident(table)}");
                cleanup.Commit();
            }
            if (S(Rows(target, null, "PRAGMA integrity_check").Single(), "integrity_check") != "ok")
                throw new IOException("Backup integrity check failed.");
            target.Close();
            // 目标已存在时发布失败，保留已有备份并避免暴露未清理的快照。
            File.Move(staged, dst, overwrite: false);
        }
        finally { File.Delete(staged); }
        Console.WriteLine("Backup integrity check passed.");
    }

    /// <summary>生成经校验且正确引用的 SQLite 标识符。</summary>
    /// <param name="identifier">由维护代码使用的数据库标识符。</param>
    /// <returns>可用于该维护语句的数据库标识符。</returns>
    static string Ident(string identifier)
    {
        MigrationRegistry.CheckIdentifier(identifier);
        return "\"" + identifier + "\"";
    }
}
