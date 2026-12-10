namespace ConsoleKit.Configuration;

// 登记语言偏好、租户词条和内容模板的迁移，按版本创建所需结构。
static partial class ContentStudio {
    /// <summary>提供本模块拥有的版本化数据库迁移，供启动及维护工具统一登记。</summary>
    /// <returns>按模块声明的迁移定义。</returns>
    internal static IReadOnlyList<MigrationSpec> Migrations()=>[
        MigrationRegistry.NewTable<LocalePreference>(10,"locale-preference"),
        MigrationRegistry.NewTable<LocaleOverride>(11,"locale-override"),
        MigrationRegistry.NewTable<ContentTemplate>(12,"content-template"),
        MigrationRegistry.NewTable<ContentTemplateRevision>(13,"content-template-revision")
    ];
}
