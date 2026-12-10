namespace ConsoleKit.Tenancy;

// 评估所有权转移的候选资格与当前所有者条件。
enum OwnershipEligibility { Eligible, MemberUnavailable, FactorRequired }

static class TenantOwnership
{
    /// <summary>判断当前所有者是否可以提名目标账号接任。</summary>
    /// <param name="current">当前所有者的账号。</param>
    /// <param name="candidate">拟接任租户所有者的账号。</param>
    /// <returns>候选账号标识符合实体 ID 格式且与当前所有者不同，返回 true。</returns>
    public static bool CanNominate(string current, string candidate)
        => ConsoleKit.Infrastructure.Foundation.SnowflakeId.IsEntityId(candidate) && !string.Equals(current, candidate, StringComparison.Ordinal);

    /// <summary>按成员存在性、启用状态、已有所有权及 MFA 绑定情况判定候选资格。</summary>
    /// <param name="existsInTenant">候选账号是否具有目标租户成员记录。</param>
    /// <param name="active">候选成员是否处于启用状态。</param>
    /// <param name="alreadyOwner">候选成员当前是否已是所有者。</param>
    /// <param name="factorEnrolled">成员是否已经完成 MFA 因子绑定。</param>
    /// <returns>候选成员不存在、未启用或已经是所有者时返回 MemberUnavailable；其余成员尚未绑定 MFA 时返回 FactorRequired，已绑定时返回 Eligible。</returns>
    public static OwnershipEligibility Assess(bool existsInTenant, bool active, bool alreadyOwner, bool factorEnrolled)
        => !existsInTenant || !active || alreadyOwner ? OwnershipEligibility.MemberUnavailable
          : !factorEnrolled ? OwnershipEligibility.FactorRequired
          : OwnershipEligibility.Eligible;
}
