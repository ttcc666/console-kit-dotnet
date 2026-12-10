using System.Text.RegularExpressions;

namespace ConsoleKit.Configuration;

// 汇集字典分组、条目键及标签的校验规则，供表单和导入流程共用。
enum RollbackDecision { Allowed, InvalidVersion, NoHistory, CurrentChanged, AlreadyCurrent }

// History is append-only: a rollback restores a value as a new version.
static class ConfigurationRules
{
    /// <summary>校验字典分组名。</summary>
    /// <param name="group">用户输入的字典分组名，允许已有的斜线分组。</param>
    /// <returns>长度为 1 至 50 且无控制字符时为 true。</returns>
    public static bool ValidDictionaryGroup(string? group) => group is {Length:>0 and <=50} && !group.Any(char.IsControl);
    /// <summary>校验展示标签。</summary>
    /// <param name="label">界面显示的文本标签。</param>
    /// <returns>长度为 1 至 120 且无控制字符时为 true。</returns>
    public static bool ValidDictionaryLabel(string? label) => label is {Length:>0 and <=120} && !label.Any(char.IsControl);
    /// <summary>校验字典条目键。</summary>
    /// <param name="key">当前资源的业务键，按该键精确匹配。</param>
    /// <returns>由 1 至 60 个英文字母、数字、下划线或连字符组成时为 true。</returns>
    public static bool ValidDictionaryKey(string key) => Regex.IsMatch(key,@"\A[a-zA-Z0-9_-]{1,60}\z");

    /// <summary>检查配置能否以普通文本保存，拒绝超长值及含敏感凭据特征的键。</summary>
    /// <param name="key">待保存的配置键，敏感凭据类名称会被拒绝。</param>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <returns>允许作为普通配置存储时为 true。</returns>
    public static bool CanStore(string key,string value)
        => value.Length<=300 && Regex.IsMatch(key,@"\A[a-zA-Z0-9_.-]{1,60}\z")
           && !Regex.IsMatch(key,"secret|password|token|private[-_.]?key|api[-_.]?key",RegexOptions.IgnoreCase);

    /// <summary>判定回滚前提，区分无历史、版本无效、并发修改及目标已是当前版本。</summary>
    /// <param name="current">持久化的最新版本，0 表示无版本历史。</param>
    /// <param name="target">拟恢复的历史版本，必须为正数。</param>
    /// <param name="expected">调用方读到的当前版本，用于检测并发变更。</param>
    /// <returns>对应的回滚决策；不执行数据库写入。</returns>
    public static RollbackDecision PlanRollback(long current,long target,long? expected)
        => target<=0 || expected is not >0 ? RollbackDecision.InvalidVersion
          : current==0 ? RollbackDecision.NoHistory
          : expected!=current ? RollbackDecision.CurrentChanged
          : target==current ? RollbackDecision.AlreadyCurrent
          : RollbackDecision.Allowed;

    /// <summary>在受检算术上下文中递增配置版本。</summary>
    /// <param name="current">要递增的当前版本号。</param>
    /// <returns>下一个版本号。</returns>
    /// <exception cref="OverflowException">当前版本已达到 Int64 上限。</exception>
    public static long NextVersion(long current)=>checked(current+1);
}
