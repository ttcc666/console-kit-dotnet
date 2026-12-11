using System.Data.Common;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using SqlSugar;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Hosting.RequestJson;
using static ConsoleKit.Infrastructure.Persistence.Store;


namespace ConsoleKit.Tenancy;

// 处理邀请的签发、有效期与消费，将一次性凭据关联到受邀账号。
// Invitation history is separate from the short-lived token table. Tokens may be
// consumed or cleaned up without erasing the record administrators need to see.
static partial class InvitationManagement
{
    // Must be called within the issuing transaction, which holds the tenant lock
    // also used by acceptance, reissuance, and explicit revocation.
    /// <summary>替换同一邮箱仍有效的邀请，并在事务内保存新凭据摘要、历史记录和审计。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="actor">执行本次变更的账号标识，供审计关联。</param>
    /// <param name="email">账号或邀请目标的邮箱。</param>
    /// <param name="expiryHours">从当前时间起计算邀请有效期的小时数。</param>
    /// <returns>供接收者消费的一次性明文邀请令牌。</returns>
    public static string Issue(DbConnection c, DbTransaction tx, string tenant, string actor, string email, int expiryHours)
    {
        var now = Now();
        var db = Orm(c, tx);
        var revoked = db.Queryable<TnInvitation>().Where(i => i.Tenant == tenant && i.Email == email && i.Status == "pending" && i.Expires > now)
            .Select(i => i.Id).ToList();
        foreach (var replaced in revoked) Audit(c, tx, tenant, actor, "invite.supersede", replaced);
        db.Updateable<TnInvitation>().SetColumns(i => new TnInvitation { Status = "revoked", Closed = now })
            .Where(i => i.Tenant == tenant && i.Email == email && i.Status == "pending" && i.Expires > now).ExecuteCommand();
        RemoveInviteTokens(c, tx, tenant, email);
        var token = Token(); var id = Key(); var digest = Digest(token); var expiry = now + 3600L * expiryHours;
        IssueInviteToken(c, tx, tenant, email, digest, expiry);
        db.Insertable(new TnInvitation { Id = id, Tenant = tenant, Email = email, Digest = digest, Created = now, Expires = expiry }).ExecuteCommand();
        Audit(c, tx, tenant, actor, "invite.create", id);
        return token;
    }

    // The caller has already re-validated the token inside the tenant lock.
    /// <summary>将匹配的待消费邀请置为已接受并记录操作者，缺少邀请记录时中止事务。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="digest">一次性凭据的摘要，以持久化摘要匹配原始令牌。</param>
    /// <param name="actor">执行本次变更的账号标识，供审计关联。</param>
    /// <exception cref="System.InvalidOperationException">当前租户中缺少与已消费凭据对应的待接受邀请。</exception>
    public static void Accepted(DbConnection c, DbTransaction tx, string tenant, string digest, string actor)
    {
        var db = Orm(c, tx);
        var found = db.Queryable<TnInvitation>().Where(i => i.Tenant == tenant && i.Digest == digest && i.Status == "pending").First();
        if (found is null) throw new InvalidOperationException("Active invitation row is missing.");
        var id = found.Id;
        var now = Now();
        db.Updateable<TnInvitation>().SetColumns(i => new TnInvitation { Status = "accepted", Closed = now })
            .Where(i => i.Tenant == tenant && i.Id == id && i.Status == "pending").ExecuteCommand();
        Audit(c, tx, tenant, actor, "invite.accept", id);
    }



    /// <summary>从请求主体读取当前操作者标识，缺失时返回空串。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <returns>当前账号标识；缺少声明时使用空串。</returns>
    static string Actor(HttpContext h) => h.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    /// <summary>对已失效或已经消费的邀请撤销操作返回 409。</summary>
    /// <returns>与业务状态对应的错误响应。</returns>
    static IResult Conflict() => ApiContract.Error(409, "该邀请已过期或已被使用，无法撤销。", "tenancy.invitation_cannot_revoke");
}
