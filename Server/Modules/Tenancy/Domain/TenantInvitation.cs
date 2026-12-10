namespace ConsoleKit.Tenancy;

// 依据邀请状态判断撤销请求能否生效。
enum InvitationRevocation { Revoke, AlreadyRevoked, NotRevocable }

static class TenantInvitation
{
    /// <summary>仅允许撤销有效期内的待处理邀请；区分已撤销与其他不可撤销状态。</summary>
    /// <param name="status">邀请记录的当前状态。revoked 表示已经撤销，pending 还需检查有效期。</param>
    /// <param name="expiry">绝对到期时间，单位为 Unix 秒。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>可撤销、已撤销或不可撤销的判定。</returns>
    public static InvitationRevocation DecideRevocation(string status, long expiry, long now)
        => status == "revoked" ? InvitationRevocation.AlreadyRevoked
          : status == "pending" && expiry > now ? InvitationRevocation.Revoke
          : InvitationRevocation.NotRevocable;
}
