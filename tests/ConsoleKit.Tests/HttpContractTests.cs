using ConsoleKit.Infrastructure.Foundation;
using ConsoleKit.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;
using Microsoft.Extensions.Localization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ConsoleKit.IntegrationTests;

// 分别在 SQLite 和 PostgreSQL 实例上核对 readiness 与错误响应。
public sealed class HttpContractTests
{
    /// <summary>在临时 SQLite 数据库中运行健康探测、HTTP 错误格式及数据库事务契约检查。</summary>
    /// <returns>所有断言和临时目录清理完成时结束的任务。</returns>
    [Fact]
    public async Task SQLite_HttpReadinessAndErrors() => await RunAsync(null);

    /// <summary>在 PostgreSQL 上执行与 SQLite 相同的 HTTP、约束分类和事务契约检查。</summary>
    /// <returns>主机检查完成并释放本测试创建的容器后结束的任务。</returns>
    /// <remarks>若设置 CONSOLEKIT_CONTRACT_TEST_POSTGRES，则直接使用该专用库并写入夹具数据；否则启动临时 PostgreSQL 17 容器。</remarks>
    [Fact]
    [Trait("Requires", "Docker")]
    public async Task PostgreSql_HttpReadinessAndErrors()
    {
        var dedicated = Environment.GetEnvironmentVariable("CONSOLEKIT_CONTRACT_TEST_POSTGRES");
        if (!string.IsNullOrWhiteSpace(dedicated))
        {
            await RunAsync(dedicated);
            return;
        }
        await using var pg = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("console_tests").WithUsername("console_test").WithPassword("fixture-password").Build();
        await pg.StartAsync();
        await RunAsync(pg.GetConnectionString());
    }

    /// <summary>启动关闭任务调度的临时主机，检查探针、401/404 响应，再验证保留期限、唯一键与引用冲突分类及借用连接的回滚。</summary>
    /// <param name="postgres">允许写入夹具的 PostgreSQL 连接串；传入 null 时主机使用临时目录中的 SQLite。</param>
    /// <returns>在 HTTP 与数据库断言全部完成、工作目录恢复后结束的任务。</returns>
    /// <remarks>临时切换进程工作目录，结束时清理 SQLite 连接池并删除临时目录。外部 PostgreSQL 数据库中的夹具数据由调用方管理。</remarks>
    private static async Task RunAsync(string? postgres)
    {
        string root = Directory.CreateTempSubdirectory("console-waf-").FullName;
        string original = Directory.GetCurrentDirectory();
        try
        {
            var config = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "test-base.json")))!;
            config["ConnectionStrings"]!["Postgres"] = postgres ?? "";
            config["Console"]!["JobsEnabled"] = false;
            await File.WriteAllTextAsync(Path.Combine(root, "appsettings.json"), config.ToJsonString());
            Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
            Directory.SetCurrentDirectory(root);
            await using var factory = new ConsoleFactory(root);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            Assert.Equal("ok", (await client.GetFromJsonAsync<JsonElement>("/healthz/live")).GetProperty("status").GetString());
            Assert.Equal("ok", (await client.GetFromJsonAsync<JsonElement>("/healthz/ready")).GetProperty("status").GetString());
            var originalCulture = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
                var localizer = factory.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
                Assert.Equal("Data dictionary", localizer["pdf.dictionary.title"].Value);
            }
            finally { CultureInfo.CurrentUICulture = originalCulture; }
            using var rejected = await client.GetAsync("/api/t/other/delivery");
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
            var error = await rejected.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("unauthenticated", error.GetProperty("code").GetString());
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr-FR;q=1,en-US;q=0.8");
            using var unknown = await client.GetAsync("/api/does-not-exist");
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Equal("not_found", (await unknown.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
            Assert.Equal("en-US", unknown.Content.Headers.ContentLanguage.Single());
            Assert.Contains("Accept-Language", unknown.Headers.Vary);
            client.DefaultRequestHeaders.AcceptLanguage.Clear();
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr-FR");
            using var unsupportedLocale = await client.GetAsync("/api/does-not-exist");
            Assert.Equal("zh-CN", unsupportedLocale.Content.Headers.ContentLanguage.Single());
            var store = factory.Services.GetRequiredService<Store>();
            using var orm = store.CreateOrmClient();
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var (id, age) in new[] { (1, 31 * 86400), (2, 86400), (3, 0) })
            {
                orm.Insertable(new ConsoleKit.Files.TransferBatch
                {
                    id = id,
                    tenant = "idle",
                    actor = "inactive",
                    status = "ready",
                    normalized = "preview",
                    created_at = now - age,
                    updated_at = now - age
                }).ExecuteCommand();
            }
            Assert.Equal((2, 1), ConsoleKit.Files.TransferCenter.Prune(store, now));
            Assert.Equal((0, 0), ConsoleKit.Files.TransferCenter.Prune(store, now));
            var previews = orm.Queryable<ConsoleKit.Files.TransferBatch>().Where(x => x.tenant == "idle").OrderBy(x => x.id).ToList();
            Assert.Collection(previews,
                row => { Assert.Equal(2L, row.id); Assert.Equal("", row.normalized); },
                row => { Assert.Equal(3L, row.id); Assert.Equal("preview", row.normalized); });
            var fixture = new ResourceRevision { Tenant = "tenant-contract", Kind = "roles", ResourceId = "fixture", Version = 1, CreatedBy = "tester", UpdatedBy = "tester" };
            orm.Ado.BeginTran();
            try
            {
                Assert.Equal(1, orm.Insertable(fixture).ExecuteCommand());
                Assert.Equal(1, orm.Queryable<ResourceRevision>().Count(x => x.Tenant == fixture.Tenant));
            }
            finally { orm.Ado.RollbackTran(); }
            Assert.Equal(0, orm.Queryable<ResourceRevision>().Count(x => x.Tenant == fixture.Tenant));
            Assert.Equal(1, orm.Insertable(fixture).ExecuteCommand());
            Assert.ThrowsAny<System.Data.Common.DbException>(() => orm.Insertable(fixture).ExecuteCommand());
            using var connection = store.Open();
            foreach (var offset in new[] { -1, 0, 1 })
            {
                orm.Insertable(new ConsoleKit.Identity.IdentityTokenRow
                {
                    Digest = $"retention-{offset}",
                    Kind = "reset",
                    Email = "expiry@example.test",
                    Expires = now + offset
                }).ExecuteCommand();
            }
            Assert.Equal(2, ConsoleKit.Identity.AccountRepository.RemoveExpiredTokens(connection, now));
            Assert.Equal(0, ConsoleKit.Identity.AccountRepository.RemoveExpiredTokens(connection, now));
            Assert.True(orm.Queryable<ConsoleKit.Identity.IdentityTokenRow>().Any(t => t.Digest == "retention-1"));
            using (var tx = connection.BeginTransaction())
            {
                var borrowed = Store.Orm(connection, tx);
                Assert.Same(connection, borrowed.Ado.Connection);
                Assert.Same(tx, borrowed.Ado.Transaction);
                var second = new ResourceRevision { Tenant = fixture.Tenant, Kind = "roles", ResourceId = "must-rollback", Version = 1, CreatedBy = "tester", UpdatedBy = "tester" };
                Assert.Equal(1, borrowed.Insertable(second).ExecuteCommand());
                Assert.True(borrowed.Queryable<ResourceRevision>().Any(x => x.ResourceId == second.ResourceId));
                tx.Rollback();
            }
            Assert.Equal(System.Data.ConnectionState.Open, connection.State);
            Assert.False(orm.Queryable<ResourceRevision>().Any(x => x.ResourceId == "must-rollback"));
            Store.Run(connection, null, "CREATE TEMP TABLE constraint_parent(id INTEGER PRIMARY KEY)");
            Store.Run(connection, null, "CREATE TEMP TABLE constraint_child(id INTEGER PRIMARY KEY,p INTEGER REFERENCES constraint_parent(id),v INTEGER NOT NULL CHECK(v>0))");
            Store.Run(connection, null, "INSERT INTO constraint_parent VALUES(1)");
            Store.Run(connection, null, "INSERT INTO constraint_child VALUES(1,1,1)");
            var duplicate = Assert.ThrowsAny<System.Data.Common.DbException>(() => Store.Run(connection, null, "INSERT INTO constraint_child VALUES(1,1,1)"));
            var foreign = Assert.ThrowsAny<System.Data.Common.DbException>(() => Store.Run(connection, null, "INSERT INTO constraint_child VALUES(2,2,1)"));
            Assert.True(Store.IsUniqueConflict(duplicate));
            Assert.False(Store.IsReferenceConflict(duplicate));
            Assert.True(Store.IsReferenceConflict(foreign));
            Assert.False(Store.IsUniqueConflict(foreign));
            foreach (var statement in new[] { "INSERT INTO constraint_child VALUES(2,1,NULL)", "INSERT INTO constraint_child VALUES(2,1,0)" })
            {
                var invalid = Assert.ThrowsAny<System.Data.Common.DbException>(() => Store.Run(connection, null, statement));
                Assert.False(Store.IsUniqueConflict(invalid));
                Assert.False(Store.IsReferenceConflict(invalid));
            }

        }
        finally
        {
            Directory.SetCurrentDirectory(original);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(root, true);
        }
    }

    /// <summary>创建使用测试配置与静态文件目录的进程内 HTTP 主机工厂。</summary>
    /// <param name="contentRoot">夹具创建的应用根目录，包含 appsettings.json 和 wwwroot。</param>
    sealed class ConsoleFactory(string contentRoot) : WebApplicationFactory<Program>
    {
        /// <summary>将测试主机的内容根绑定到本次夹具目录，使应用发现对应的配置文件。</summary>
        /// <param name="builder">WebApplicationFactory 为被测应用提供的主机构建器。</param>
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseContentRoot(contentRoot);
    }
}
