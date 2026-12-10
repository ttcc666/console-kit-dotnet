using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Infrastructure.Persistence;

// 备份清单把数据库快照、文件和恢复所需材料关联起来，校验时按清单核对。
static partial class BackupInventory
{
    private const int InventoryLimit = 10000;
    private const int ManifestBytes = 8 * 1024 * 1024;
    private const int DumpReadLimit = 32 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    /// <summary>描述带长度和哈希的清单条目。</summary>
    /// <param name="Path">待匹配的路径或访问资源地址。</param>
    /// <param name="Bytes">以字节为单位的内容长度。</param>
    /// <param name="Sha256">清单中记录的 SHA-256 十六进制摘要。</param>
    internal sealed record Entry(string Path, long Bytes, string Sha256);
    /// <summary>描述尚待远程核实的对象。</summary>
    /// <param name="Provider">存储后端标识或注入的数据保护服务。</param>
    /// <param name="ObjectKey">存储提供方命名空间内的对象键。</param>
    /// <param name="Bytes">以字节为单位的内容长度。</param>
    internal sealed record Remote(string Provider, string ObjectKey, long Bytes);
    /// <summary>描述备份数据库和配套文件清单。</summary>
    /// <param name="FormatVersion">清单格式版本。</param>
    /// <param name="DatabaseFormat">数据库备份格式标识。</param>
    /// <param name="CreatedAt">创建记录时的 Unix 时间戳（秒）。</param>
    /// <param name="Database">数据库快照对应的清单条目。</param>
    /// <param name="LocalFiles">本地存储对象的清单条目。</param>
    /// <param name="KeyRing">数据保护密钥文件清单。</param>
    /// <param name="UnverifiedRemoteObjects">清单记录但仍需外部核实的远端对象。</param>
    /// <param name="ProtectedMfaAccounts">快照内受密钥保护的 MFA 账号数量。</param>
    /// <param name="UnreferencedLocalPaths">本地目录中未关联到备份记录的路径。</param>
    internal sealed record Manifest(int FormatVersion, string DatabaseFormat, long CreatedAt, Entry Database,
        Entry[] LocalFiles, Entry[] KeyRing, Remote[] UnverifiedRemoteObjects, int ProtectedMfaAccounts, string[] UnreferencedLocalPaths);
    /// <summary>描述文件记录对应的存储对象。</summary>
    /// <param name="Tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="Id">本次操作定位的业务标识。</param>
    /// <param name="Provider">存储后端标识或注入的数据保护服务。</param>
    /// <param name="Bytes">以字节为单位的内容长度。</param>
    /// <param name="State">资源当前所处的业务状态。</param>
    sealed record Asset(string Tenant, string Id, string Provider, long Bytes, string State);
    /// <summary>描述快照中可核实的文件与 MFA 元数据。</summary>
    /// <param name="Format">数据库快照或清单的格式标记。</param>
    /// <param name="Assets">从数据库快照读取的文件资产记录。</param>
    /// <param name="MfaCount">受备份密钥保护的 MFA 账号数量。</param>
    sealed record Metadata(string Format, IReadOnlyList<Asset> Assets, int MfaCount);

    /// <summary>对快照及配套目录重新测量并发布备份清单。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="artifact">已完成的数据库备份文件路径。</param>
    /// <param name="path">待匹配的路径或访问资源地址。</param>
    /// <param name="files">待盘点的本地文件资产根目录。</param>
    /// <param name="keys">待盘点的数据保护密钥目录。</param>
    /// <exception cref="System.IO.InvalidDataException">序列化清单超过允许的最大长度。</exception>
    public static void Write(Store store, string artifact, string path, string? files, string? keys)
    {
        string dest = Path.GetFullPath(path);
        var result = Measure(store, artifact, files, keys);
        byte[] encoded = JsonSerializer.SerializeToUtf8Bytes(result, Json);
        if (encoded.Length > ManifestBytes) throw new InvalidDataException("Manifest exceeds the single-file limit.");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var output = new FileStream(dest, options)) output.Write(encoded);
        Summary(result);
    }

    /// <summary>对照清单重新核实数据库、文件和密钥材料，按需持久化本次验证结果。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="artifact">已完成的数据库备份文件路径。</param>
    /// <param name="path">待匹配的路径或访问资源地址。</param>
    /// <param name="files">待盘点的本地文件资产根目录。</param>
    /// <param name="keys">待盘点的数据保护密钥目录。</param>
    /// <param name="record">是否记录本次成功校验结果。</param>
    /// <exception cref="System.IO.InvalidDataException">清单无效或备份内容与清单不符。</exception>
    public static void Verify(Store store, string artifact, string path, string? files, string? keys, bool record)
    {
        var manifestPath = Path.GetFullPath(path);
        RejectLink(manifestPath);
        if (new FileInfo(manifestPath).Length > ManifestBytes) throw new InvalidDataException("Manifest too large.");
        var data = File.ReadAllBytes(manifestPath);
        var expected = JsonSerializer.Deserialize<Manifest>(data, Json);
        if (expected is null || expected.FormatVersion != 1 || expected.Database is null || expected.UnverifiedRemoteObjects is null || expected.UnreferencedLocalPaths is null)
            throw new InvalidDataException("Unsupported or incomplete backup manifest.");
        var actual = Measure(store, artifact, files, keys);
        if (expected.DatabaseFormat != actual.DatabaseFormat || expected.Database.Bytes != actual.Database.Bytes || expected.Database.Sha256 != actual.Database.Sha256)
            throw new InvalidDataException("Database artifact hash or format does not match manifest.");
        Match(expected.LocalFiles, actual.LocalFiles, "local files");
        Match(expected.KeyRing, actual.KeyRing, "key ring");
        if (!expected.UnverifiedRemoteObjects.SequenceEqual(actual.UnverifiedRemoteObjects) || expected.ProtectedMfaAccounts != actual.ProtectedMfaAccounts)
            throw new InvalidDataException("Database attachment or MFA inventory does not match manifest.");
        if (!expected.UnreferencedLocalPaths.SequenceEqual(actual.UnreferencedLocalPaths))
            throw new InvalidDataException("Unreferenced local files changed since the manifest was created.");
        if (record)
        {
            if (!store.IsPostgres && !File.Exists(store.Path))
                throw new InvalidOperationException("Verification succeeded but --record needs an existing migrated application database.");
            using var c = store.Open(); using var tx = c.BeginTransaction();
            Run(c, tx, "INSERT INTO consolekit_restore_checks(id,manifest_sha,checked_at,database_format,local_count,key_count,remote_count) VALUES($0,$1,$2,$3,$4,$5,$6)",
                Key(), Convert.ToHexString(SHA256.HashData(data)), Now(), actual.DatabaseFormat, actual.LocalFiles.Length, actual.KeyRing.Length, actual.UnverifiedRemoteObjects.Length);
            tx.Commit();
        }
        Summary(actual);
        Console.WriteLine("Backup manifest verified. Restore on an isolated instance and verify login, tenant access, and object retrieval.");
    }

    /// <summary>对比有序清单条目，缺失、多出或被修改时抛出无效数据异常。</summary>
    /// <param name="recorded">已由备份清单记录的条目。</param>
    /// <param name="live">从实际备份目录重新测得的条目。</param>
    /// <param name="kind">资源、记录或迁移对象的类别。</param>
    /// <exception cref="System.IO.InvalidDataException">实际条目与清单存在增减或修改。</exception>
    static void Match(Entry[] recorded, Entry[] live, string kind)
    {
        if (recorded is null || !recorded.SequenceEqual(live))
            throw new InvalidDataException("Inventory mismatch for " + kind + " (missing, extra, or modified path).");
    }
    /// <summary>向控制台写出操作结果摘要。</summary>
    /// <param name="result">要输出或返回给调用方的处理结果。</param>
    static void Summary(Manifest result)
    {
        Console.WriteLine($"Inventory: {result.DatabaseFormat}; {result.LocalFiles.Length} local files, {result.KeyRing.Length} key-ring files, {result.ProtectedMfaAccounts} MFA accounts.");
        if (result.UnreferencedLocalPaths.Length > 0)
            Console.WriteLine($"{result.UnreferencedLocalPaths.Length} local paths are not referenced by database metadata; review before cutover.");
        if (result.UnverifiedRemoteObjects.Length > 0)
            Console.WriteLine($"{result.UnverifiedRemoteObjects.Length} cloud objects are INVENTORIED BUT NOT VERIFIED; keep an independent bucket snapshot and run provider recovery checks.");
    }

    /// <summary>测量快照、关联资产与密钥目录并生成清单，远程对象单独列出。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="requestedArtifact">要读取并核对的备份产物路径。</param>
    /// <param name="files">待盘点的本地文件资产根目录。</param>
    /// <param name="keys">待盘点的数据保护密钥目录。</param>
    /// <returns>数据库、目录、密钥与尚未远程验证对象的测量结果。</returns>
    static Manifest Measure(Store store, string requestedArtifact, string? files, string? keys)
    {
        var artifact = Path.GetFullPath(requestedArtifact);
        RejectLink(artifact);
        string filesPath = Path.GetFullPath(files ?? store.Settings.Require("Files:Root"), store.ContentRoot);
        string keysPath = Path.GetFullPath(keys ?? store.Settings.Require("Console:KeyDirectory"), store.ContentRoot);
        if (Inside(filesPath, keysPath) || Inside(keysPath, filesPath) || Inside(filesPath, artifact) || Inside(keysPath, artifact))
            throw new InvalidDataException("Backup artifact, file storage and key ring must be separate.");
        var before = StatAndHash(artifact, Path.GetFileName(artifact));
        byte[] magic = new byte[16];
        using (var stream = File.OpenRead(artifact)) stream.ReadExactly(magic);
        Metadata meta = magic.AsSpan().StartsWith("SQLite format 3\0"u8) ? ReadSQLite(artifact) :
            magic.AsSpan().StartsWith("PGDMP"u8) ? ReadDump(store, artifact) : throw new InvalidDataException("Expected a SQLite snapshot or PostgreSQL custom dump.");
        var after = StatAndHash(artifact, Path.GetFileName(artifact));
        if (before != after) throw new InvalidDataException("Database artifact changed while it was being verified.");
        if (meta.Assets.Any(a => a.State != "ready"))
            throw new InvalidDataException("Database has incomplete upload/delete metadata. Resolve outstanding file states before taking a consistent backup.");
        var all = Tree(filesPath);
        var keyRing = Tree(keysPath);
        if (meta.MfaCount > 0 && !keyRing.Any(k => k.Path.StartsWith("key-", StringComparison.Ordinal) && k.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Encrypted MFA accounts exist but the Data Protection key ring is missing.");
        var byPath = all.ToDictionary(x => x.Path, StringComparer.Ordinal);
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        var remote = new List<Remote>();
        foreach (var a in meta.Assets)
        {
            if (!SafePart().IsMatch(a.Tenant) || !SafePart().IsMatch(a.Id) || !SafePart().IsMatch(a.Provider) || a.Bytes <= 0)
                throw new InvalidDataException("Database contains invalid file metadata.");
            string relative = a.Tenant + "/" + a.Id;
            if (a.Provider == "local")
            {
                if (!byPath.TryGetValue(relative, out var file) || a.Bytes != file.Bytes)
                    throw new InvalidDataException("A database-referenced local file is missing or has an incorrect byte length.");
                referenced.Add(relative);
            }
            else remote.Add(new(a.Provider, "consolekit/" + relative, a.Bytes));
        }
        return new(1, meta.Format, Now(), before, all, keyRing, remote.OrderBy(r => r.Provider, StringComparer.Ordinal).ThenBy(r => r.ObjectKey, StringComparer.Ordinal).ToArray(),
            meta.MfaCount, all.Select(x => x.Path).Where(path => !referenced.Contains(path)).ToArray());
    }

    /// <summary>以 SQLite 读取独立快照，验证其完整性、临时身份表及资产元数据。</summary>
    /// <param name="artifact">已完成的数据库备份文件路径。</param>
    /// <returns>快照内文件记录和受保护 MFA 账号数量等元数据。</returns>
    static Metadata ReadSQLite(string artifact)
    {
        // A copied live main file can have committed frames or rollback pages outside the hash.
        // Inventory only self-contained artifacts generated with the SQLite backup API.
        foreach (var sidecar in new[] { artifact + "-wal", artifact + "-journal" })
            if (File.Exists(sidecar) && new FileInfo(sidecar).Length > 0)
                throw new InvalidDataException("SQLite backup is not self-contained; create it with the backup command.");
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = artifact, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 10 }.ToString());
        c.Open(); using var tx = c.BeginTransaction(deferred: true);
        if (Rows(c, tx, "PRAGMA integrity_check").Select(r => S(r, "integrity_check")).ToArray() is not ["ok"] ||
           Rows(c, tx, "PRAGMA foreign_key_check").Count > 0) throw new InvalidDataException("SQLite backup integrity or foreign-key check failed.");
        var names = Rows(c, tx, "SELECT name FROM sqlite_master WHERE type='table'").Select(r => S(r, "name")).ToHashSet(StringComparer.Ordinal);
        if (!names.Contains("tenants") || !names.Contains("accounts")) throw new InvalidDataException("Unrecognized SQLite backup.");
        foreach (var table in DatabaseTools.EphemeralTables)
            if (names.Contains(table) && Rows(c, tx, $"SELECT 1 FROM {table} LIMIT 1").Count > 0)
                throw new InvalidDataException("SQLite backup contains session or pending MFA data.");
        var assets = new List<Asset>();
        if (names.Contains("file_assets"))
            foreach (var r in Rows(c, tx, "SELECT t,id,provider,bytes,state FROM file_assets ORDER BY t,id LIMIT 10001"))
                assets.Add(new(S(r, "t"), S(r, "id"), S(r, "provider"), N(r, "bytes"), S(r, "state")));
        if (assets.Count > InventoryLimit) throw new InvalidDataException("File inventory exceeds the single-manifest limit.");
        int count = names.Contains("mfa_factors") ? checked((int)N(Rows(c, tx, "SELECT count(*) AS n FROM mfa_factors").Single(), "n")) : 0;
        tx.Commit(); return new("sqlite", assets, count);
    }

    /// <summary>通过 PostgreSQL 工具读取归档元数据，供清单核对资产及 MFA 记录。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="path">待匹配的路径或访问资源地址。</param>
    /// <returns>快照内文件记录和受保护 MFA 账号数量等元数据。</returns>
    static Metadata ReadDump(Store store, string path)
    {
        string tool = store.Settings["Migrations:PgRestore"] ?? "pg_restore";
        if (tool != "pg_restore" && !Path.IsPathFullyQualified(tool))
            throw new InvalidOperationException("Migrations:PgRestore must be a trusted absolute executable path (or pg_restore on PATH).");
        var listing = ReadTool(tool, ["--list", "--", path]);
        var tableNames = DumpTable().Matches(listing).Select(m => m.Groups["table"].Value).ToHashSet(StringComparer.Ordinal);
        if (!tableNames.Contains("accounts") || !tableNames.Contains("tenants"))
            throw new InvalidDataException("Unrecognized PostgreSQL backup.");
        var assets = new List<Asset>();
        if (tableNames.Contains("file_assets"))
        {
            var rows = ReadCopy(tool, path, "file_assets");
            foreach (var values in rows)
            {
                if (!long.TryParse(values.GetValueOrDefault("bytes"), System.Globalization.CultureInfo.InvariantCulture, out long size))
                    throw new InvalidDataException("Invalid file length in PostgreSQL backup.");
                assets.Add(new(values.GetValueOrDefault("t") ?? "", values.GetValueOrDefault("id") ?? "", values.GetValueOrDefault("provider") ?? "",
                    size, values.GetValueOrDefault("state") ?? ""));
            }
        }
        int mfa = tableNames.Contains("mfa_factors") ? ReadCopy(tool, path, "mfa_factors").Count : 0;
        return new("postgresql-custom", assets, mfa);
    }

    /// <summary>从指定表的转储输出中解析 COPY 数据行和列值。</summary>
    /// <param name="tool">读取备份时调用的 PostgreSQL 工具。</param>
    /// <param name="path">待匹配的路径或访问资源地址。</param>
    /// <param name="table">数据表名称或已登记的表结构。</param>
    /// <returns>按清单所需表读出的行，以列名访问字段。</returns>
    static List<Dictionary<string, string>> ReadCopy(string tool, string path, string table)
    {
        // pg_restore is only used to inspect COPY output to stdout. Never execute archive SQL during inventory.
        var text = ReadTool(tool, ["--data-only", "--table=" + table, "--file=-", "--", path]);
        var result = new List<Dictionary<string, string>>();
        string[]? columns = null;
        bool observed = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (columns is null)
            {
                var match = CopyStatement().Match(line);
                if (match.Success && match.Groups["table"].Value.Trim('"') == table)
                {
                    var spec = match.Groups["cols"].Value.Split(',').Select(s => s.Trim().Trim('"')).ToArray();
                    if (spec.Length == 0 || spec.Distinct(StringComparer.Ordinal).Count() != spec.Length || spec.Any(s => !SafePart().IsMatch(s)))
                        throw new InvalidDataException("Invalid COPY schema in PostgreSQL archive.");
                    columns = spec; observed = true;
                }
                continue;
            }
            if (line == "\\.") { columns = null; continue; }
            var pieces = line.Split('\t');
            if (pieces.Length != columns.Length) throw new InvalidDataException("Invalid COPY row in PostgreSQL archive.");
            result.Add(columns.Select((c, i) => (c, pieces[i])).ToDictionary(x => x.c, x => x.Item2, StringComparer.Ordinal));
            if (result.Count > InventoryLimit) throw new InvalidDataException("PostgreSQL object inventory exceeds the single-manifest limit.");
        }
        if (columns is not null || !observed) throw new InvalidDataException("PostgreSQL backup must contain standard pg_dump COPY data.");
        return result;
    }

    /// <summary>同步执行归档检查工具并读取其输出。</summary>
    /// <param name="executable">待启动的 PostgreSQL 客户端工具路径。</param>
    /// <param name="args">传给命令行工具的参数列表。</param>
    /// <returns>外部工具产生且通过限额检查的标准输出。</returns>
    static string ReadTool(string executable, string[] args)
        => ReadToolAsync(executable, args).GetAwaiter().GetResult();
    /// <summary>启动外部维护工具，限制输出读取并检查进程执行结果。</summary>
    /// <param name="executable">待启动的 PostgreSQL 客户端工具路径。</param>
    /// <param name="args">传给命令行工具的参数列表。</param>
    /// <returns>外部工具产生且通过限额检查的标准输出。</returns>
    static async Task<string> ReadToolAsync(string executable, string[] args)
    {
        using var p = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            }
        };
        foreach (var a in args) p.StartInfo.ArgumentList.Add(a);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = deadline.Token;
        if (!p.Start()) throw new IOException("PostgreSQL archive reader could not start.");
        try
        {
            var err = p.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
            var result = new StringBuilder();
            var buffer = new char[8192]; int n;
            while ((n = await p.StandardOutput.ReadAsync(buffer.AsMemory(), ct)) > 0)
            {
                if (result.Length + n > DumpReadLimit) throw new InvalidDataException("PostgreSQL archive inventory output exceeds limit.");
                result.Append(buffer, 0, n);
            }
            await Task.WhenAll(p.WaitForExitAsync(ct), err);
            if (p.ExitCode != 0) throw new InvalidDataException("pg_restore could not inspect the archive. Check the tool and backup format.");
            return result.ToString();
        }
        catch
        {
            if (!p.HasExited) try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }
    }

    /// <summary>枚举目录中的备份材料并按稳定顺序生成相对路径和摘要。</summary>
    /// <param name="root">作为遍历起点的根目录或部门标识。</param>
    /// <returns>按稳定顺序排列的相对路径、字节数及文件摘要。</returns>
    static Entry[] Tree(string root)
    {
        if (!Directory.Exists(root)) return [];
        RejectLink(root);
        var result = new List<Entry>();
        var pending = new Stack<string>(); pending.Push(root);
        int visited = 0;
        while (pending.Count > 0)
        {
            var folder = pending.Pop();
            foreach (var child in Directory.EnumerateFileSystemEntries(folder))
            {
                if (++visited > InventoryLimit) throw new InvalidDataException("Backup directory exceeds the single-manifest limit.");
                var attributes = File.GetAttributes(child);
                if (attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException("Backup inventory refuses symbolic links.");
                if (attributes.HasFlag(FileAttributes.Directory)) pending.Push(child);
                else
                {
                    var relative = Path.GetRelativePath(root, child).Replace('\\', '/');
                    if (relative.Length > 256) throw new InvalidDataException("A backup path exceeds the inventory limit.");
                    result.Add(StatAndHash(child, relative));
                }
            }
        }
        return result.OrderBy(x => x.Path, StringComparer.Ordinal).ToArray();
    }

    /// <summary>检查文件属性并计算长度和 SHA-256，使用清单可见名称记录结果。</summary>
    /// <param name="path">待匹配的路径或访问资源地址。</param>
    /// <param name="visibleName">写入清单的相对路径名。</param>
    /// <returns>当前文件对应的路径、字节数和哈希条目。</returns>
    static Entry StatAndHash(string path, string visibleName)
    {
        RejectLink(path);
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
        long length = f.Length;
        byte[] hash = SHA256.HashData(f);
        if (f.Length != length) throw new InvalidDataException("A backup file changed while it was being hashed.");
        return new(visibleName, length, Convert.ToHexString(hash));
    }

    /// <summary>判断候选路径解析后是否在指定目录内。</summary>
    /// <param name="root">作为遍历起点的根目录或部门标识。</param>
    /// <param name="candidate">需要核对其归属目录的候选路径。</param>
    /// <returns>候选路径落在指定目录的允许范围内时为 true。</returns>
    static bool Inside(string root, string candidate)
    {
        var rel = Path.GetRelativePath(root, candidate);
        return rel == "." || (!Path.IsPathRooted(rel) && rel != ".." && !rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }
    /// <summary>检查文件路径并拒绝链接或重解析点。</summary>
    /// <param name="path">待匹配的路径或访问资源地址。</param>
    /// <exception cref="System.IO.InvalidDataException">待盘点路径是重解析点。</exception>
    static void RejectLink(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException("Backup inventory refuses symbolic links.");
    }
    /// <summary>返回用于校验对象路径片段的正则。</summary>
    /// <returns>与当前维护格式匹配的正则表达式。</returns>
    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SafePart();
    /// <summary>返回用于识别转储表名的正则。</summary>
    /// <returns>与当前维护格式匹配的正则表达式。</returns>
    [GeneratedRegex(@"^\d+;.*?\bTABLE DATA\s+\S+\s+(?<table>[a-z_][a-z0-9_]*)\s+", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex DumpTable();
    /// <summary>返回用于识别 COPY 语句的正则。</summary>
    /// <returns>与当前维护格式匹配的正则表达式。</returns>
    [GeneratedRegex("^COPY\\s+(?:[a-zA-Z0-9_\"]+\\.)?(?<table>[a-zA-Z0-9_\"]+)\\s+\\((?<cols>[^)]+)\\)\\s+FROM stdin;$", RegexOptions.CultureInvariant)]
    private static partial Regex CopyStatement();
}
