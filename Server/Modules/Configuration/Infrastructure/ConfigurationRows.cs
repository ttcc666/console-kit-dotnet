using SqlSugar;

namespace ConsoleKit.Configuration;

// 映射配置记录、版本和菜单节点，列名与已发布的数据库结构一致。
// Mappings to the existing, migration-managed tables. CodeFirst must not
// rewrite their established primary keys, checks, or foreign keys.
[SugarTable("dictionary_entries")]
internal sealed class DictionaryEntryRecord {
    [SugarColumn(IsPrimaryKey=true)] public string t {get;set;}="";
    [SugarColumn(IsPrimaryKey=true)] public string id {get;set;}="";
    public string name {get;set;}="";
    public string entry_group {get;set;}="";
    public string entry_key {get;set;}="";
    public string label {get;set;}="";
    public int active {get;set;}=1;
}

[SugarTable("config_entries")]
internal sealed class ConfigEntryRecord {
    [SugarColumn(IsPrimaryKey=true)] public string t {get;set;}="";
    [SugarColumn(IsPrimaryKey=true)] public string id {get;set;}="";
    public string name {get;set;}="";
    public string value {get;set;}="";
}

[SugarTable("config_versions")]
internal sealed class ConfigVersionRow {
    [SugarColumn(IsPrimaryKey=true)] public string t {get;set;}="";
    [SugarColumn(IsPrimaryKey=true)] public string id {get;set;}="";
    [SugarColumn(IsPrimaryKey=true)] public long version {get;set;}
    public string name {get;set;}="";
    public string value {get;set;}="";
    public long? at {get;set;}
    public string? actor {get;set;}
    public string action {get;set;}="";
    public long? source_version {get;set;}
}

[SugarTable("menu_nodes")]
internal class MenuNodeRow {
    [SugarColumn(IsPrimaryKey=true)] public string t {get;set;}="";
    [SugarColumn(IsPrimaryKey=true)] public string id {get;set;}="";
    public string kind {get;set;}="";
    public string label {get;set;}="";
    [SugarColumn(IsNullable=true)] public string? label_key {get;set;}
    [SugarColumn(ColumnDataType="text",IsNullable=true)] public string? labels_json {get;set;}
    [SugarColumn(IsNullable=true)] public string? icon {get;set;}
    [SugarColumn(IsNullable=true)] public string? parent_id {get;set;}
    [SugarColumn(IsNullable=true)] public string? route_key {get;set;}
    [SugarColumn(IsNullable=true)] public string? permission {get;set;}
    public int sort_order {get;set;}
    public int visible {get;set;}
}

[SugarTable("platform_menu_nodes")]
internal sealed class PlatformMenuNodeRow : MenuNodeRow { }

[SugarTable("menu_node_settings")]
internal sealed class MenuNodeSettings {
    [SugarColumn(IsPrimaryKey=true)] public string t {get;set;}="";
    [SugarColumn(IsPrimaryKey=true)] public string id {get;set;}="";
    [SugarColumn(IsNullable=true)] public string? component_key {get;set;}
    public int enabled {get;set;}
    public int version {get;set;}
}
