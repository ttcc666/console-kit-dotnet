using System.Data.Common;

namespace ConsoleKit.Operations;

internal interface IInboxService
{
    bool MarkRead(DbConnection c, DbTransaction tx, string tenant, string user, string id);
    int MarkAllRead(DbConnection c, DbTransaction tx, string tenant, string user);
    bool Delete(DbConnection c, DbTransaction tx, string tenant, string user, string id);
    int DeliverOnce(DbConnection c, DbTransaction tx, string tenant, string[] users, string id, string title, string body, long created);
    int DeliveredCount(DbConnection c, DbTransaction tx, string tenant, string id);
    int ReadReceipts(DbConnection c, string tenant, string id);
    int Unread(DbConnection c, string tenant, string user);
    List<Inbox.RecipientReadItem> BatchRecipients(DbConnection c, string tenant, string id, PageQuery query);
}

// 向集成与实时模块暴露站内信投递及阅读统计契约。
internal static class Inbox
{
    internal sealed record RecipientReadItem(string UserId, string Email, bool Seen, long DeliveredAt, long? ReadAt);

    private static IInboxService? _service;
    private static IInboxService Service => _service ?? throw new InvalidOperationException("Inbox service has not been registered.");

    internal static void Register(IInboxService service) => _service = service;

    internal static bool MarkRead(DbConnection c, DbTransaction tx, string tenant, string user, string id)
        => Service.MarkRead(c, tx, tenant, user, id);

    internal static int MarkAllRead(DbConnection c, DbTransaction tx, string tenant, string user)
        => Service.MarkAllRead(c, tx, tenant, user);

    internal static bool Delete(DbConnection c, DbTransaction tx, string tenant, string user, string id)
        => Service.Delete(c, tx, tenant, user, id);

    internal static int DeliverOnce(DbConnection c, DbTransaction tx, string tenant, string[] users, string id, string title, string body, long created)
        => Service.DeliverOnce(c, tx, tenant, users, id, title, body, created);

    internal static int DeliveredCount(DbConnection c, DbTransaction tx, string tenant, string id)
        => Service.DeliveredCount(c, tx, tenant, id);

    internal static int ReadReceipts(DbConnection c, string tenant, string id)
        => Service.ReadReceipts(c, tenant, id);

    internal static int Unread(DbConnection c, string tenant, string user)
        => Service.Unread(c, tenant, user);

    internal static List<RecipientReadItem> BatchRecipients(DbConnection c, string tenant, string id, PageQuery query)
        => Service.BatchRecipients(c, tenant, id, query);
}
