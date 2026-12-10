using static ConsoleKit.Infrastructure.Persistence.Store;
using System.Data.Common;
using System.Globalization;

namespace ConsoleKit.Operations;

// 统一持久化审计事件，供业务写入与其所在事务一起提交。
static class AuditLog
{
    /// <summary>写入一条归属当前租户或平台的审计事件。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="uid">当前账号标识。</param>
    /// <param name="action">持久化到审计或版本记录的动作标识。</param>
    /// <param name="target">本次操作指向的目标；省略时为 null。</param>
    public static void Audit(DbConnection c, DbTransaction? tx, string? tenant, string? uid, string action, string? target = null)
        => Insert(c, tx, tenant, uid, action, target);
    /// <summary>创建审计行并保存，供调用方关联额外详情。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="uid">当前账号标识。</param>
    /// <param name="action">持久化到审计或版本记录的动作标识。</param>
    /// <param name="target">本次操作指向的目标。</param>
    /// <returns>新审计记录的数值 ID。</returns>
    internal static long Insert(DbConnection c, DbTransaction? tx, string? tenant, string? uid, string action, string? target)
    {
        long id = long.Parse(Key(), CultureInfo.InvariantCulture);
        var orm = Orm(c, tx);
        orm.Insertable(new OpsAuditRow { Id = id, Tenant = tenant, Actor = uid, Action = action, Target = target, At = Now() }).ExecuteCommand();
        var ip = RequestIpContext.Ip;
        if (!string.IsNullOrEmpty(ip))
            orm.Insertable(new OpsAuditIpRow { Id = id, Ip = ip, IpLocation = IpLocationResolver.Resolve(ip) }).ExecuteCommand();
        return id;
    }
}
