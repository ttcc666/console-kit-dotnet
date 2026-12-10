using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ConsoleKit.Infrastructure.Foundation;
using ConsoleKit.Configuration;
using ConsoleKit.Infrastructure.Persistence;
using ConsoleKit.Tenancy;
using ConsoleKit.Integrations.Delivery;
using ConsoleKit.Operations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Testcontainers.PostgreSql;

namespace ConsoleKit.IntegrationTests;

// 以重复的租户局部键和并发请求检查隔离，同时核对列表批量查询与编辑冲突。
public sealed class ListOptimizationTests
{
    const string Tenant = "list-check";
    const string Owner = "0000000000000000000000000000aa01";
    const string Viewer = "0000000000000000000000000000aa02";
    const string Password = "Local-List-Test-5355";
    const string OwnerEmail = "fixture-owner@example.test";
    const string ViewerEmail = "fixture-viewer@example.test";

    /// <summary>验证列表按页批量加载版本、成员选项单独授权获取，以及编辑冲突和租户隔离。</summary>
    /// <returns>由完整列表与写入夹具返回的任务。</returns>
    /// <remarks>默认使用临时 SQLite；配置 CONSOLEKIT_OPT_TEST_POSTGRES 时，应指向可写入固定测试主键的专用空库。</remarks>
    [Fact]
    public Task ListVersionsAndMemberOptions_AreBatchedWithoutInlineOptions() =>
        VerifyTenantWrites(Environment.GetEnvironmentVariable("CONSOLEKIT_OPT_TEST_POSTGRES"));

    /// <summary>在新建的 PostgreSQL 17 容器中复核跨租户查询、事务快照和并发编辑行为。</summary>
    /// <returns>数据库容器启动、回归流程和容器释放完成后结束的任务。</returns>
    [Fact]
    [Trait("Requires", "Docker")]
    public async Task PostgreSql_TenantListsAndConcurrentEdits()
    {
        await using var pg = new PostgreSqlBuilder("postgres:17-alpine").WithDatabase("console_lists")
            .WithUsername("fixture").WithPassword("fixture-password").Build();
        await pg.StartAsync();
        await VerifyTenantWrites(pg.GetConnectionString());
    }

    /// <summary>从真实 HTTP 入口验证角色版本按页读取、成员编辑选项授权，以及同一编辑版本的并发写入只成功一次。</summary>
    /// <param name="postgres">已准备的专用空 PostgreSQL 库连接串；传入 null 时使用临时 SQLite 数据库。</param>
    /// <returns>两个登录角色的 HTTP 流程及平台查询、岗位、投递和租户隔离断言完成后结束的任务。</returns>
    /// <remarks>使用活动监听器控制读写交错，确保列表正文与编辑版本来自同一快照。临时主机关闭周期任务及自动投递，退出时恢复进程工作目录并清理 SQLite 连接池和测试文件。</remarks>
    /// <exception cref="TimeoutException">用于并发快照检查的读写握手在 15 秒内未完成。</exception>
    private static async Task VerifyTenantWrites(string? postgres)
    {
        // Set only by a test runner pointed at a dedicated empty PostgreSQL database.
        var root = Directory.CreateTempSubdirectory("console-list-").FullName;
        var old = Directory.GetCurrentDirectory();
        try
        {
            var cfg = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "test-base.json")))!;
            cfg["ConnectionStrings"]!["Postgres"] = postgres ?? "";
            cfg["Console"]!["JobsEnabled"] = false;
            // The fixture invokes the worker directly to control the timing of retries.
            cfg["Delivery"]!["Enabled"] = false;
            cfg["RateLimit"]!["ApiPerMinute"] = 1000;
            cfg["RateLimit"]!["CredentialPermitLimit"] = 20;
            await File.WriteAllTextAsync(Path.Combine(root, "appsettings.json"), cfg.ToJsonString());
            Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
            Directory.SetCurrentDirectory(root);
            await using var factory = new ListFactory(root);
            using var owner = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            using var viewer = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var store = factory.Services.GetRequiredService<Store>();
            Seed(store);
            await VerifySameKeyTenantReads(store);
            await Login(owner, OwnerEmail, true);
            await Login(viewer, ViewerEmail, false);

            var observed = new ConcurrentQueue<Activity>();
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == FoundationModule.Activity.Name,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = a => { if (a.OperationName is "resource_revision.page" or "db.orm") observed.Enqueue(a); }
            };
            ActivitySource.AddActivityListener(listener);

            var scope = "/api/t/" + Tenant;
            var rolePage = await owner.GetFromJsonAsync<JsonElement>(scope + "/roles?pageSize=50");
            var roles = rolePage.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(50, roles.Length);
            Assert.Equal(0, roles[0].GetProperty("editVersion").GetInt64());
            Assert.Equal(7, roles[1].GetProperty("editVersion").GetInt64());
            Assert.Equal(0, roles[2].GetProperty("editVersion").GetInt64());
            var page = Assert.Single(observed, x => x.OperationName == "resource_revision.page");
            Assert.Equal(50, page.GetTagItem("page.rows"));
            Assert.Single(observed, x => x.OperationName == "db.orm" && x.ParentSpanId == page.SpanId);
            await owner.GetFromJsonAsync<JsonElement>(scope + "/roles?q=nonexistent-fixture");
            Assert.Single(observed, x => x.OperationName == "resource_revision.page");

            var id = roles[1].GetProperty("id").GetString();
            var body = new { name = "Role 002 updated", grants = Array.Empty<string>(), editVersion = 7 };
            Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync(scope + "/roles/" + id, body)).StatusCode);
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await owner.PutAsJsonAsync(scope + "/roles/" + id, body)).StatusCode);
            var changed = await owner.GetFromJsonAsync<JsonElement>(scope + "/roles?q=Role%20002%20updated");
            Assert.Equal(8, changed.GetProperty("items")[0].GetProperty("editVersion").GetInt64());

            var members = await owner.GetFromJsonAsync<JsonElement>(scope + "/members?pageSize=20");
            Assert.False(members.TryGetProperty("options", out _));
            var filtered = await owner.GetFromJsonAsync<JsonElement>(scope + "/members?q=member-70&roles=1&status=active&sort=desc&page=2&pageSize=2");
            Assert.Equal(10, filtered.GetProperty("total").GetInt32());
            Assert.Equal(5, filtered.GetProperty("totalPages").GetInt32());
            Assert.Equal("707", filtered.GetProperty("items")[0].GetProperty("id").GetString());
            Assert.Equal(10, filtered.GetProperty("facets").GetProperty("roles")[0].GetProperty("count").GetInt32());
            var first = members.GetProperty("items")[0];
            Assert.Equal("Department 001", first.GetProperty("departmentName").GetString());
            Assert.Equal("Role 001", first.GetProperty("roles")[0].GetProperty("name").GetString());
            Assert.Equal("Position 001", first.GetProperty("positions")[0].GetProperty("name").GetString());
            var options = await owner.GetFromJsonAsync<JsonElement>(scope + "/member-edit-options");
            foreach (var key in new[] { "departments", "roles", "positions" })
                Assert.Equal(500, options.GetProperty(key).GetArrayLength());
            Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync(scope + "/member-edit-options")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/t/other-list-check/member-edit-options")).StatusCode);
            var created = await owner.PostAsJsonAsync(scope + "/departments", new { name = "Concurrency fixture" });
            created.EnsureSuccessStatusCode();
            var departmentId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
            var path = scope + "/departments/" + departmentId;
            var contenders = await Task.WhenAll(new[] { "Concurrency A", "Concurrency B" }.Select(async name =>
            {
                using var response = await owner.PutAsJsonAsync(path, new { name, editVersion = 1 });
                return (name, response.StatusCode);
            }));
            var winner = Assert.Single(contenders, x => x.StatusCode == HttpStatusCode.OK);
            Assert.Single(contenders, x => x.StatusCode == HttpStatusCode.PreconditionFailed);
            var updated = (await owner.GetFromJsonAsync<JsonElement>(scope + "/departments?q=Concurrency")).GetProperty("items")[0];
            Assert.Equal(winner.name, updated.GetProperty("name").GetString());
            Assert.Equal(2, updated.GetProperty("editVersion").GetInt64());
            using var missing = await owner.PutAsJsonAsync(path, new { name = "Missing revision" });
            Assert.Equal((HttpStatusCode)428, missing.StatusCode);
            var problem = await missing.Content.ReadFromJsonAsync<JsonElement>();
            var trace = problem.GetProperty("traceId").GetString();
            Assert.NotEqual("unavailable", trace);
            var failures = (await owner.GetFromJsonAsync<JsonElement>(scope + "/audit/failures?q=" + trace)).GetProperty("items");
            Assert.Contains(failures.EnumerateArray(), x => x.GetProperty("traceId").GetString() == trace &&
                x.GetProperty("event").GetString() == "request.edit_version_required");
            var versionLookup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var writerDone = new ManualResetEventSlim();
            using var snapshotListener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == FoundationModule.Activity.Name,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStarted = activity =>
                {
                    if (activity.OperationName == "resource_revision.page" && versionLookup.TrySetResult() &&
                        !writerDone.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException("Concurrent edit did not finish.");
                }
            };
            ActivitySource.AddActivityListener(snapshotListener);
            var pendingPage = Task.Run(() => owner.GetFromJsonAsync<JsonElement>(scope + "/departments?q=Concurrency"));
            try
            {
                await versionLookup.Task.WaitAsync(TimeSpan.FromSeconds(15));
                using var snapshotEdit = await owner.PutAsJsonAsync(path, new { name = "After snapshot", editVersion = 2 });
                snapshotEdit.EnsureSuccessStatusCode();
            }
            finally { writerDone.Set(); }
            var snapshot = (await pendingPage).GetProperty("items")[0];
            Assert.Equal(winner.name, snapshot.GetProperty("name").GetString());
            Assert.Equal(2, snapshot.GetProperty("editVersion").GetInt64());
            CheckPlatformUsers(store);
            CheckPositionValidation(store);
            await CheckDeliveryCompletion(store, factory.Services.GetRequiredService<DeliveryWorker>());
        }
        finally
        {
            Directory.SetCurrentDirectory(old);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(root, true);
        }
    }

    /// <summary>验证平台用户分页只统计活跃租户关系，且用户列表不读取密码哈希或整行数据。</summary>
    /// <param name="store">已写入编号 700 至 723 的成员账号和两个租户的夹具数据库。</param>
    /// <remarks>新增跨租户成员关系和一个平台管理员，记录实际 SQL 条数；有数据的第一页执行两条，空页只执行一条。</remarks>
    private static void CheckPlatformUsers(Store store)
    {
        using var orm = store.CreateOrmClient();
        orm.Insertable(new TnPlatformAdmin { User = "700" }).ExecuteCommand();
        orm.Insertable(new[]{new TnMember{Tenant="other-list-check",User="700"},
            new TnMember{Tenant="other-list-check",User="701",Active=0}}).ExecuteCommand();
        var statements = new List<string>();
        orm.Aop.OnLogExecuting = (sql, _) => statements.Add(sql);
        var first = TenantAdministrationRepository.Users(orm, new PageQuery { Q = "MEMBER-70", PageSize = 2 });
        Assert.True(first.HasNext);
        var rows = JsonSerializer.SerializeToElement(first.Items);
        Assert.Equal("member-700@example.test", rows[0].GetProperty("email").GetString());
        Assert.True(rows[0].GetProperty("isPlatformAdmin").GetBoolean());
        Assert.Equal(2, rows[0].GetProperty("tenantCount").GetInt32());
        Assert.Equal("701", rows[1].GetProperty("id").GetString());
        Assert.False(rows[1].GetProperty("isPlatformAdmin").GetBoolean());
        Assert.Equal(1, rows[1].GetProperty("tenantCount").GetInt32());
        Assert.Equal(3, statements.Count);
        Assert.DoesNotContain("hash", statements[1], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"(?i)^\s*select\s+(?:\S+\.)?\*", statements[1]);
        var last = TenantAdministrationRepository.Users(orm, new PageQuery { Q = "member-70", Page = 5, PageSize = 2 });
        Assert.False(last.HasNext);
        Assert.Equal("708", JsonSerializer.SerializeToElement(last.Items)[0].GetProperty("id").GetString());
        statements.Clear();
        var empty = TenantAdministrationRepository.Users(orm, new PageQuery { Q = "member-70", Page = 6, PageSize = 2 });
        Assert.Empty(empty.Items);
        Assert.False(empty.HasNext);
        Assert.Single(statements);
    }

    /// <summary>检查批量岗位校验只执行一次查询，并区分已分配的停用岗位、未分配的停用岗位和外租户岗位。</summary>
    /// <param name="store">包含当前租户多个岗位、查看者既有关联及第二个租户的夹具数据库。</param>
    /// <remarks>先停用 1 和 201 号岗位，并插入另一租户的 999 号岗位；分别以 1、20、200 个候选项检查查询次数。</remarks>
    private static void CheckPositionValidation(Store store)
    {
        using var sql = store.CreateOrmClient();
        sql.Updateable<TnPosition>().SetColumns(p => p.Active == 0)
            .Where(p => p.Tenant == Tenant && (p.Id == "1" || p.Id == "201")).ExecuteCommand();
        sql.Insertable(new TnPosition { Tenant = "other-list-check", Id = "999", Name = "Other", Code = "foreign" }).ExecuteCommand();
        var statements = new List<string>();
        sql.Aop.OnLogExecuting = (statement, _) => statements.Add(statement);
        foreach (int size in new[] { 1, 20, 200 })
        {
            statements.Clear();
            var ids = Enumerable.Range(1, size).Select(x => x.ToString()).ToArray();
            Assert.Equal(size, OrganizationRepository.CountAssignablePositions(sql, Tenant, Viewer, ids));
            Assert.Single(statements);
        }
        // Position 1 is disabled but already assigned. 201 is disabled and unassigned.
        Assert.Equal(1, OrganizationRepository.CountAssignablePositions(sql, Tenant, Viewer, ["1", "201", "999", "missing"]));
    }

    /// <summary>模拟批次完成更新未命中，检查同一事务中的收件箱与审计写入一起回滚；恢复后重复处理应只送达一次。</summary>
    /// <param name="store">含目标租户及收件人的测试库，允许插入批次并创建临时测试用的触发器。</param>
    /// <param name="worker">以该库为后端的投递工作器，测试直接按批次 ID 调用以控制重试时点。</param>
    /// <returns>验证原子性、重试幂等以及列表仅投影摘要字段后完成的任务。</returns>
    /// <remarks>按数据库类型创建阻止完成写入的触发器，并在 finally 中移除。保留已成功完成的批次，用于比对单条记录与列表投影。</remarks>
    private static async Task CheckDeliveryCompletion(Store store, DeliveryWorker worker)
    {
        using var c = store.Open();
        var sql = Store.Orm(c);
        const long id = 9007199254740993;
        const string batchId = "9007199254740993";
        sql.Insertable(new DeliveryBatch
        {
            Id = id,
            Tenant = Tenant,
            CreatedBy = Owner,
            UpdatedBy = Owner,
            Version = 1,
            Status = "queued",
            NextAt = long.MaxValue,
            Title = "Atomic delivery",
            Audience = "user",
            Body = "private body",
            Recipients = JsonSerializer.Serialize(new[] { Viewer })
        }).ExecuteCommand();
        // Simulate a completion that affected zero rows, after the worker has staged the inbox and audit writes.
        if (store.IsPostgres)
        {
            Store.Run(c, null, "CREATE FUNCTION skip_delivery_completion() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NULL; END $$");
            Store.Run(c, null, "CREATE TRIGGER skip_completion BEFORE UPDATE ON delivery_batches FOR EACH ROW WHEN (NEW.status='complete') EXECUTE FUNCTION skip_delivery_completion()");
        }
        else
        {
            Store.Run(c, null, "CREATE TRIGGER skip_completion BEFORE UPDATE ON delivery_batches WHEN NEW.status='complete' BEGIN SELECT RAISE(IGNORE); END");
        }
        try
        {
            await worker.ProcessAsync(batchId);
            var pending = DeliveryRepository.Find(c, Tenant, id)!;
            Assert.Equal("queued", pending.Status);
            Assert.Equal(0, pending.ReceiptCount);
            Assert.Equal(0, sql.Queryable<OpsInboxRow>().Count(x => x.Tenant == Tenant && x.Id == batchId));
            Assert.Equal(0, sql.Queryable<OpsAuditRow>().Count(x => x.Tenant == Tenant && x.Action == "delivery.inbox_processed" && x.Target == batchId));
        }
        finally
        {
            Store.Run(c, null, store.IsPostgres ? "DROP TRIGGER skip_completion ON delivery_batches" : "DROP TRIGGER skip_completion");
            if (store.IsPostgres) Store.Run(c, null, "DROP FUNCTION skip_delivery_completion()");
        }
        await worker.ProcessAsync(batchId);
        await worker.ProcessAsync(batchId);
        Assert.Equal(1, sql.Queryable<OpsInboxRow>().Count(x => x.Tenant == Tenant && x.Id == batchId && x.User == Viewer));
        Assert.Equal(1, sql.Queryable<OpsAuditRow>().Count(x => x.Tenant == Tenant && x.Action == "delivery.inbox_processed" && x.Target == batchId));
        var expected = DeliveryMapping.Summarize(DeliveryRepository.Find(c, Tenant, id)!);
        Assert.Equal("complete", expected.Status);
        Assert.Equal(1, expected.ReceiptCount);
        Assert.Equal(batchId, expected.Id);
        var statements = new List<string>();
        var summaries = DeliveryRepository.SummaryRows(c, Tenant, new PageQuery { Q = "Atomic delivery" });
        summaries.Context.Aop.OnLogExecuting = (statement, _) => statements.Add(statement);
        Assert.Equal(expected, DeliveryMapping.Summarize(Assert.Single(summaries.ToList())));
        var statement = Assert.Single(statements);
        Assert.DoesNotContain("body", statement, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("recipients", statement, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("*", statement);
    }

    /// <summary>使用同一局部业务键验证租户过滤器在交错执行和并发读取时各自使用正确的租户参数。</summary>
    /// <param name="store">已包含两个租户以及主租户 500 个角色的夹具库。</param>
    /// <returns>两个租户的配置详情和分页结果均已通过断言时完成的任务。</returns>
    /// <remarks>先提交两个租户同键的配置及另一租户同号的角色；随后在一条连接上交换查询顺序，并在独立连接上并发读取。系统级角色计数应能看到两租户共 501 条记录。</remarks>
    private static async Task VerifySameKeyTenantReads(Store store)
    {
        const string other = "other-list-check";
        const string id = "123456789";
        using var c = store.Open();
        using (var tx = c.BeginTransaction())
        {
            foreach (var tenant in new[] { Tenant, other })
                ConfigurationRepository.InsertConfig(c, tx, tenant, id, tenant, "ok");
            Store.Orm(c, tx).Insertable(new TnRole { Tenant = other, Id = "1", Name = "Other role" }).ExecuteCommand();
            tx.Commit();
        }
        // 先创建两个租户的查询再交错执行，检验过滤器捕获的是各自的租户。
        var first = Store.TenantOrm(c, null, Tenant).Queryable<TnRole>();
        var second = Store.TenantOrm(c, null, other).Queryable<TnRole>();
        Assert.Equal("Other role", second.Where(r => r.Id == "1").First().Name);
        Assert.Equal("Role 001", first.Where(r => r.Id == "1").First().Name);
        Assert.Equal(501, Store.Orm(c).Queryable<TnRole>().Count());
        await Task.WhenAll(new[] { Tenant, other }.Select(tenant => Task.Run(() =>
        {
            using var connection = store.Open();
            Assert.Equal(tenant, ConfigHistoryRepository.Read(connection, null, tenant, id)!.Name);
            var page = ConfigurationRepository.List(connection, null, tenant, "config", new PageQuery { PageSize = 1 });
            Assert.Equal(tenant, Assert.Single(page)["name"]);
            Assert.Empty(ConfigurationRepository.List(connection, null, tenant, "config", new PageQuery { Page = 2, PageSize = 1 }));
        })));
    }

    /// <summary>建立列表与并发测试所需的两个活跃租户、账号和组织关系，并设置跨资源或跨租户的同号版本样本。</summary>
    /// <param name="store">已完成迁移且不含本夹具固定主键的测试数据库。</param>
    /// <remarks>主租户插入 500 个角色、部门和岗位。所有夹具账号使用同一测试密码，并关联第一个部门、角色和岗位。</remarks>
    private static void Seed(Store store)
    {
        // <summary>将夹具中的数值序号格式化为可在不同运行区域复用的业务键。</summary>
        // <param name="n">账号、岗位、角色或部门的测试序号。</param>
        // <returns>使用固定区域格式的十进制字符串。</returns>
        static string Id(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var orm = store.CreateOrmClient();
        orm.Insertable(new[] { new TnTenant { Id = Tenant, Name = "List test" }, new TnTenant { Id = "other-list-check", Name = "Unrelated" } }).ExecuteCommand();
        orm.Insertable(new[]{new TenantLifecycleRecord{Id=1,Tenant=Tenant,State="active",Plan="standard"},
            new TenantLifecycleRecord{Id=2,Tenant="other-list-check",State="active",Plan="standard"}}).ExecuteCommand();
        orm.Insertable(Enumerable.Range(1, 500).Select(n => new TnRole { Tenant = Tenant, Id = Id(n), Name = $"Role {n:000}" }).ToArray()).ExecuteCommand();
        orm.Insertable(Enumerable.Range(1, 500).Select(n => new TnDepartment { Tenant = Tenant, Id = Id(n), Name = $"Department {n:000}" }).ToArray()).ExecuteCommand();
        orm.Insertable(Enumerable.Range(1, 500).Select(n => new TnPosition { Tenant = Tenant, Id = Id(n), Name = $"Position {n:000}", Code = $"P-{n:000}" }).ToArray()).ExecuteCommand();
        var hasher = new PasswordHasher<string>();
        var hash = hasher.HashPassword(OwnerEmail, Password);
        var accounts = Enumerable.Range(700, 24).Select(n => new TnAccount { Id = Id(n), Email = $"member-{n:000}@example.test", Hash = hash }).ToList();
        accounts.Add(new TnAccount { Id = Owner, Email = OwnerEmail, Hash = hash });
        accounts.Add(new TnAccount { Id = Viewer, Email = ViewerEmail, Hash = hash });
        orm.Insertable(accounts.ToArray()).ExecuteCommand();
        orm.Insertable(accounts.Select(x => new TnMember { Tenant = Tenant, User = x.Id, Owner = x.Id == Owner ? 1 : 0, Department = Id(1) }).ToArray()).ExecuteCommand();
        orm.Insertable(accounts.Select(x => new TnMemberRole { Tenant = Tenant, User = x.Id, Role = Id(1) }).ToArray()).ExecuteCommand();
        orm.Insertable(accounts.Select(x => new TnMemberPosition { Tenant = Tenant, User = x.Id, Position = Id(1) }).ToArray()).ExecuteCommand();
        // Same resource ID can exist in another tenant or resource type.
        orm.Insertable(new[]{
            Version(Tenant,"roles",Id(2),7),Version(Tenant,"members",Id(1),41),Version("other-list-check","roles",Id(1),51),
        }).ExecuteCommand();
    }

    /// <summary>构造资源编辑版本样本；由调用方统一插入数据库。</summary>
    /// <param name="tenant">版本记录所属租户。</param>
    /// <param name="kind">资源类别，与租户及业务 ID 共同标识记录。</param>
    /// <param name="id">租户内资源的业务 ID，可与其他租户或类别重复。</param>
    /// <param name="value">测试希望仓储返回的编辑版本号。</param>
    /// <returns>创建者和更新者均标记为 fixture 的版本实体。</returns>
    private static ResourceRevision Version(string tenant, string kind, string id, long value)
        => new() { Tenant = tenant, Kind = kind, ResourceId = id, Version = value, CreatedBy = "fixture", UpdatedBy = "fixture" };
    /// <summary>按测试账号完成密码登录，需要高权限时继续绑定并确认 TOTP，刷新身份变化后的 CSRF 令牌。</summary>
    /// <param name="client">保留测试主机会话 Cookie 的 HTTP 客户端，后续请求沿用登录身份。</param>
    /// <param name="email">Seed 创建的账号邮箱，对应测试固定密码。</param>
    /// <param name="mfa">是否为此账号启动 MFA 绑定并提交服务端密钥生成的动态码。</param>
    /// <returns>客户端具备登录身份以及当前会话的 CSRF 请求头后完成的任务。</returns>
    private static async Task Login(HttpClient client, string email, bool mfa)
    {
        await Csrf(client);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/login", new { email, password = Password })).StatusCode);
        await Csrf(client);
        if (!mfa) return;
        var enroll = await client.PostAsJsonAsync("/api/security/enroll/start", new { password = Password });
        enroll.EnsureSuccessStatusCode();
        var payload = await enroll.Content.ReadFromJsonAsync<JsonElement>();
        var verified = await client.PostAsJsonAsync("/api/security/enroll/confirm", new { code = Totp(payload.GetProperty("secret").GetString()!) });
        verified.EnsureSuccessStatusCode();
        await Csrf(client);
    }
    /// <summary>从当前浏览器会话读取防伪令牌，并替换客户端默认请求头中的旧令牌。</summary>
    /// <param name="client">持有本次测试 Cookie 的客户端，后续写请求通过默认请求头使用新值。</param>
    /// <returns>令牌响应被读取且 X-CSRF-TOKEN 请求头更新后完成的任务。</returns>
    private static async Task Csrf(HttpClient client)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/csrf")).GetProperty("token").GetString();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token);
    }
    /// <summary>从绑定响应中的密钥计算当前 UTC 30 秒时间片的动态码，供测试确认 MFA 使用。</summary>
    /// <param name="secret">服务端签发的无填充大写 Base32 密钥。</param>
    /// <returns>经 HMAC-SHA1 和动态截断计算出的六位十进制字符串，保留前导零。</returns>
    private static string Totp(string secret)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        List<byte> key = [];
        int bits = 0, value = 0;
        foreach (char ch in secret)
        {
            value = (value << 5) | alphabet.IndexOf(ch); bits += 5;
            if (bits >= 8) { bits -= 8; key.Add((byte)((value >> bits) & 255)); }
        }
        byte[] counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var signed = HMACSHA1.HashData(key.ToArray(), counter);
        return ((BinaryPrimitives.ReadInt32BigEndian(signed.AsSpan(signed[^1] & 15, 4)) & int.MaxValue) % 1_000_000)
            .ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }
    /// <summary>为租户列表测试创建使用独立配置与静态文件根目录的应用工厂。</summary>
    /// <param name="root">夹具生成的临时内容目录，包含当前测试实例所用的配置和 wwwroot。</param>
    sealed class ListFactory(string root) : WebApplicationFactory<Program>
    {
        /// <summary>将被测应用的内容根切换至该夹具的临时目录。</summary>
        /// <param name="builder">测试应用工厂在启动前提供的主机构建器。</param>
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseContentRoot(root);
    }
}
