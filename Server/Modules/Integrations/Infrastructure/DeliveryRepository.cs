using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations.Delivery;

// 分别读取投递摘要、原始目标和收件人，投递重试沿用已持久化的请求。
internal static class DeliveryRepository
{
    /// <summary>构建当前租户的批次摘要查询，应用过滤、排序、分页和字段投影。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>仅投影投递摘要字段的分页查询。</returns>
    internal static ISugarQueryable<DeliveryBatch> SummaryRows(DbConnection c, string tenant, PageQuery query)
    {
        return TenantOrm(c, null, tenant).Queryable<DeliveryBatch>().Where(x => x.DeletedAt == null)
            .WhereIF(!string.IsNullOrEmpty(query.Q), x => x.Title.Contains(query.Q!))
            .WhereIF(query.From.HasValue, x => x.CreatedAt >= query.From!.Value)
            .WhereIF(query.To.HasValue, x => x.CreatedAt <= query.To!.Value)
            .OrderByDescending(x => x.Id)
            .Select(x => new DeliveryBatch
            {
                Id = x.Id,
                Title = x.Title,
                Audience = x.Audience,
                Status = x.Status,
                Attempts = x.Attempts,
                ReceiptCount = x.ReceiptCount,
                FailedCount = x.FailedCount,
                CreatedAt = x.CreatedAt,
                UpdatedAt = x.UpdatedAt,
                Version = x.Version
            });
    }

    /// <summary>按租户和 ID 查找未删除的投递批次。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>对应租户下尚未删除的批次；未找到时为 null。</returns>
    internal static DeliveryBatch? Find(DbConnection c, string tenant, long id)
        => TenantOrm(c, null, tenant).Queryable<DeliveryBatch>().Single(x => x.Id == id && x.DeletedAt == null);

    /// <summary>根据租户与提交键查找已有批次，用于幂等重入。</summary>
    /// <param name="unit">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="submissionKey">标识一次业务提交的幂等键。</param>
    /// <returns>原提交键对应的批次；首次提交没有记录时为 null。</returns>
    internal static DeliveryBatch? BySubmission(SqlSugarClient unit, string tenant, string submissionKey)
        => unit.Queryable<DeliveryBatch>().Single(x => x.Tenant == tenant && x.SubmissionKey == submissionKey);

    /// <summary>读取批次最初指定的受众目标，供请求重放校验。</summary>
    /// <param name="unit">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>创建该批次时保存的原始收件目标；没有请求记录时为 null。</returns>
    internal static DeliveryRequest? OriginalTarget(SqlSugarClient unit, long id)
        => unit.Queryable<DeliveryRequest>().Single(x => x.BatchId == id);

    /// <summary>根据受众类别展开当前活动成员，最多取上限加一人以识别溢出。</summary>
    /// <param name="unit">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="audience">投递目标类别，如全员、指定角色或用户。</param>
    /// <param name="target">本次操作指向的目标。</param>
    /// <param name="max">允许的收件人数；查询最多返回该值加一以检测超限。</param>
    /// <returns>按用户标识排序的活动收件人集合。</returns>
    internal static List<string> Recipients(SqlSugarClient unit, string tenant, string? audience, string? target, int max)
    {
        var members = unit.Queryable<DeliveryMemberRecord>().Where(x => x.Tenant == tenant && x.Active == 1);
        return audience == "role" ?
            unit.Queryable<DeliveryMemberRecord, DeliveryMemberRoleRecord>((m, r) => new JoinQueryInfos(JoinType.Inner, m.Tenant == r.Tenant && m.UserId == r.UserId))
            .Where((m, r) => m.Tenant == tenant && m.Active == 1 && r.RoleId == target).OrderBy((m, r) => m.UserId)
            .Select((m, r) => m.UserId).Take(max + 1).ToList()
            : members.WhereIF(audience == "user", x => x.UserId == target).WhereIF(audience == "department", x => x.Department == target)
                .OrderBy(x => x.UserId).Select(x => x.UserId).Take(max + 1).ToList();
    }

    /// <summary>写入投递批次，存在提交键时同时保存原始目标。</summary>
    /// <param name="unit">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="row">当前正在处理的持久化记录。</param>
    /// <param name="target">本次操作指向的目标。</param>
    internal static void Insert(SqlSugarClient unit, DeliveryBatch row, string? target)
    {
        unit.Insertable(row).ExecuteCommand();
        if (row.SubmissionKey is not null)
            unit.Insertable(new DeliveryRequest { BatchId = row.Id, TargetId = row.Audience == "all" ? "" : target! }).ExecuteCommand();
    }

    /// <summary>将失败或部分完成批次恢复为待处理，清零尝试次数并递增版本。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <returns>成功更新的批次数。</returns>
    internal static int Retry(DbConnection c, string tenant, long id, long now)
    {
        var sql = Orm(c);
        return sql.Updateable<DeliveryBatch>().SetColumns(x => new DeliveryBatch { Status = "queued", Attempts = 0, NextAt = now, UpdatedAt = now, Version = x.Version + 1 })
            .Where(x => x.Id == id && x.Tenant == tenant && (x.Status == "failed" || x.Status == "partial")).ExecuteCommand();
    }

    /// <summary>查询最多 25 个已到期且未删除的待排队或处理中的批次。</summary>
    /// <param name="sql">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <returns>按下次处理时间排序的候选批次，最多 25 条。</returns>
    internal static List<DeliveryBatch> Due(SqlSugarClient sql, long now)
        => sql.Queryable<DeliveryBatch>().Where(x => x.DeletedAt == null &&
            (x.Status == "queued" || x.Status == "processing") && x.NextAt <= now)
            .OrderBy(x => x.NextAt).Take(25).ToList();

    /// <summary>有条件地推迟批次下次分派时刻，以协调多个轮询者。</summary>
    /// <param name="sql">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <param name="next">领取分派机会后写入的下一允许分派时间。</param>
    /// <returns>满足更新或删除条件的行数，未匹配时为 0。</returns>
    internal static int ReserveDispatch(SqlSugarClient sql, long id, long now, long next)
        => sql.Updateable<DeliveryBatch>().SetColumns(x => new DeliveryBatch { NextAt = next })
            .Where(x => x.Id == id && x.NextAt <= now && (x.Status == "queued" || x.Status == "processing")).ExecuteCommand();

    /// <summary>按批次 ID 读取后台处理所需的数据。</summary>
    /// <param name="sql">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>给定 ID 的未删除批次；未找到或已删除时为 null。</returns>
    internal static DeliveryBatch? FindForProcessing(SqlSugarClient sql, long id)
        => sql.Queryable<DeliveryBatch>().Single(x => x.Id == id && x.DeletedAt == null);

    /// <summary>根据版本和可处理状态认领租约，增加尝试次数并记录节点与租约到期时间。</summary>
    /// <param name="sql">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="version">操作依据的记录版本。</param>
    /// <param name="node">认领批次的处理节点标识。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <param name="leaseSeconds">一次认领的有效秒数。</param>
    /// <returns>更新行数；零表示认领失败。</returns>
    internal static int Claim(SqlSugarClient sql, long id, long version, string node, long now, int leaseSeconds)
        => sql.Updateable<DeliveryBatch>()
            .SetColumns(x => new DeliveryBatch { Status = "processing", UpdatedAt = now, UpdatedBy = node, Version = x.Version + 1, Attempts = x.Attempts + 1, NextAt = now + leaseSeconds })
            .Where(x => x.Id == id && x.Version == version && (x.Status == "queued" || x.Status == "processing")).ExecuteCommand();

    /// <summary>以认领版本为条件，保存完成状态、累计回执数及未投递数量。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="version">操作依据的记录版本。</param>
    /// <param name="status">用于判定或写回的业务状态。</param>
    /// <param name="count">已经持久化的投递回执数。</param>
    /// <param name="failed">尚未成功送达的接收者数量。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <returns>满足更新或删除条件的行数，未匹配时为 0。</returns>
    internal static int Complete(DbConnection c, DbTransaction tx, long id, long version, string status, int count, int failed, long now)
        => Orm(c, tx).Updateable<DeliveryBatch>()
            .SetColumns(x => new DeliveryBatch { Status = status, ReceiptCount = count, FailedCount = failed, Version = x.Version + 1, UpdatedAt = now })
            .Where(x => x.Id == id && x.Version == version && x.Status == "processing").ExecuteCommand();

    /// <summary>记录一次处理失败，并根据策略更新状态和下次重试时间。</summary>
    /// <param name="sql">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="version">操作依据的记录版本。</param>
    /// <param name="status">用于判定或写回的业务状态。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <param name="retry">失败后允许再次处理的时间。</param>
    internal static void FailAttempt(SqlSugarClient sql, long id, long version, string status, long now, int retry)
        => sql.Updateable<DeliveryBatch>()
            .SetColumns(x => new DeliveryBatch { Status = status, Version = x.Version + 1, UpdatedAt = now, NextAt = now + retry })
            .Where(x => x.Id == id && x.Version == version).ExecuteCommand();
}
