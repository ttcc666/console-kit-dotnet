namespace ConsoleKit.Files;

// 登记导入批次的数据库迁移，供预检结果跨请求保存。
static partial class TransferCenter {
    /// <summary>提供本模块拥有的版本化数据库迁移，供启动及维护工具统一登记。</summary>
    /// <returns>按模块声明的迁移定义。</returns>
    internal static IReadOnlyList<MigrationSpec> Migrations()=>[
        MigrationRegistry.NewTable<TransferBatch>(14,"transfer-batches")
    ];
}
