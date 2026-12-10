namespace ConsoleKit.Tenancy;

// 定义部门数据范围，并在层级关系中计算可见的后代节点。
// These scopes only apply to the member directory, where both subject and rows
// have a meaningful account/department. They do not change administrative RBAC.
static class DirectoryPolicy
{
    /// <summary>判断角色数据范围模式是否属于允许集合。</summary>
    /// <param name="mode">当前采用的范围模式或迁移执行方式。</param>
    /// <returns>属于已支持的数据范围模式时为 true。</returns>
    public static bool Valid(string mode) => mode is "all" or "own" or "department" or "subtree" or "custom";

    /// <summary>从根部门沿父子关系收集后代，用已访问集合避免重复遍历。</summary>
    /// <param name="root">作为遍历起点的根目录或部门标识。</param>
    /// <param name="nodes">部门节点及其父子关系。</param>
    /// <returns>从根部门能够到达的部门标识集合。</returns>
    public static HashSet<string> Descendants(string root, IEnumerable<(string Id, string? Parent)> nodes)
    {
        var children = nodes.Where(n => n.Parent is not null).ToLookup(n => n.Parent!, n => n.Id, StringComparer.Ordinal);
        var result = new HashSet<string>(StringComparer.Ordinal) { root };
        var remaining = new Queue<string>();
        remaining.Enqueue(root);
        while (remaining.TryDequeue(out var current))
            foreach (var child in children[current])
                if (result.Add(child)) remaining.Enqueue(child);
        return result;
    }
}
