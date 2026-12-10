using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Operations;

// 写入收件箱时检查已有收件记录，支持重复处理同一投递批次。
internal static class InboxRepository
{
    internal static bool MarkRead(DbConnection c, DbTransaction tx, string tenant, string user, string id)
    {
        var updated = Orm(c, tx).Updateable<OpsInboxRow>().SetColumns(x => x.Seen == 1)
            .Where(x => x.Tenant == tenant && x.User == user && x.Id == id).ExecuteCommand() > 0;
        if (updated) RecordReadTime(c, tx, tenant, user, id, Now());
        return updated;
    }

    internal static int MarkAllRead(DbConnection c, DbTransaction tx, string tenant, string user)
    {
        var orm = Orm(c, tx);
        var unreadIds = orm.Queryable<OpsInboxRow>().Where(x => x.Tenant == tenant && x.User == user && x.Seen == 0).Select(x => x.Id).ToList();
        if (unreadIds.Count == 0) return 0;
        var count = orm.Updateable<OpsInboxRow>().SetColumns(x => x.Seen == 1)
            .Where(x => x.Tenant == tenant && x.User == user && x.Seen == 0).ExecuteCommand();
        var now = Now();
        foreach (var id in unreadIds) RecordReadTime(c, tx, tenant, user, id, now);
        return count;
    }

    internal static bool Delete(DbConnection c, DbTransaction tx, string tenant, string user, string id)
    {
        var orm = Orm(c, tx);
        var deleted = orm.Deleteable<OpsInboxRow>().Where(x => x.Tenant == tenant && x.User == user && x.Id == id).ExecuteCommand() > 0;
        if (deleted) orm.Deleteable<OpsInboxReadReceiptRow>().Where(x => x.Tenant == tenant && x.User == user && x.InboxId == id).ExecuteCommand();
        return deleted;
    }

    internal static void RecordReadTime(DbConnection c, DbTransaction tx, string tenant, string user, string id, long readAt)
    {
        var orm = Orm(c, tx);
        if (!orm.Queryable<OpsInboxReadReceiptRow>().Any(x => x.Tenant == tenant && x.User == user && x.InboxId == id))
            orm.Insertable(new OpsInboxReadReceiptRow { Tenant = tenant, User = user, InboxId = id, ReadAt = readAt }).ExecuteCommand();
    }

    internal static int DeliverOnce(DbConnection c, DbTransaction tx, string tenant, string[] users, string id, string title, string body, long created)
    {
        var db = Orm(c, tx);
        var existing = db.Queryable<OpsInboxRow>().Where(x => x.Tenant == tenant && x.Id == id && users.Contains(x.User))
            .Select(x => x.User).ToList().ToHashSet(StringComparer.Ordinal);
        var missing = users.Where(user => !existing.Contains(user)).Select(user => new OpsInboxRow
        {
            Tenant = tenant,
            User = user,
            Id = id,
            Title = title,
            Body = body,
            At = created,
            Seen = 0
        }).ToArray();
        return missing.Length == 0 ? 0 : db.Insertable(missing).ExecuteCommand();
    }

    internal static int DeliveredCount(DbConnection c, DbTransaction tx, string tenant, string id)
        => TenantOrm(c, tx, tenant).Queryable<OpsInboxRow>().Count(x => x.Id == id);

    internal static int ReadReceipts(DbConnection c, string tenant, string id)
        => TenantOrm(c, null, tenant).Queryable<OpsInboxRow>().Count(x => x.Id == id && x.Seen == 1);

    internal static int Unread(DbConnection c, string tenant, string user)
        => TenantOrm(c, null, tenant).Queryable<OpsInboxRow>().Count(x => x.User == user && x.Seen == 0);

    internal static List<Inbox.RecipientReadItem> BatchRecipients(DbConnection c, string tenant, string id, PageQuery query)
        => Orm(c).Queryable<OpsInboxRow, OpsAccountRow, OpsInboxReadReceiptRow>((x, a, r) => new JoinQueryInfos(
                JoinType.Left, x.User == a.Id,
                JoinType.Left, x.Tenant == r.Tenant && x.User == r.User && x.Id == r.InboxId))
            .Where((x, a, r) => x.Tenant == tenant && x.Id == id)
            .WhereIF(query.Term.Length > 0, (x, a, r) => SqlFunc.CharIndexNew(SqlFunc.IsNull(a.Email, "").ToLower(), query.Term) > 0)
            .OrderBy((x, a, r) => x.Seen, OrderByType.Desc).OrderBy((x, a, r) => a.Email)
            .Select((x, a, r) => new { x.User, Email = SqlFunc.IsNull(a.Email, x.User), x.Seen, x.At, r.ReadAt })
            .ReadPage(query)
            .ConvertAll(x => new Inbox.RecipientReadItem(x.User, x.Email, x.Seen != 0, x.At, x.ReadAt));
}
