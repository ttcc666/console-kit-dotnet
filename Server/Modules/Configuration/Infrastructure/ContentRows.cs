using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 区分账号级语言偏好和租户级内容，并分别映射模板当前值及历史版本。
[SugarTable("vnext_locale_preferences")]
public sealed class LocalePreference {
    [SugarColumn(IsPrimaryKey=true,Length=64)] public string account {get;set;}="";
    [SugarColumn(Length=12)] public string locale {get;set;}="";
}
[SugarTable("vnext_locale_overrides")]
[SugarIndex("ux_vnext_locale_scope",nameof(tenant),OrderByType.Asc,nameof(locale),OrderByType.Asc,nameof(message_key),OrderByType.Asc,true)]
public sealed class LocaleOverride {
    [SugarColumn(IsPrimaryKey=true)] public long id {get;set;}
    [SugarColumn(Length=64)] public string tenant {get;set;}="";
    [SugarColumn(Length=12)] public string locale {get;set;}="";
    [SugarColumn(Length=100)] public string message_key {get;set;}="";
    [SugarColumn(Length=200)] public string message_value {get;set;}="";
}
[SugarTable("vnext_content_templates")]
[SugarIndex("ux_vnext_template_scope",nameof(tenant),OrderByType.Asc,nameof(template_key),OrderByType.Asc,true)]
public sealed class ContentTemplate {
    [SugarColumn(IsPrimaryKey=true)] public long id {get;set;}
    [SugarColumn(Length=64)] public string tenant {get;set;}="";
    [SugarColumn(Length=64)] public string template_key {get;set;}="";
    [SugarColumn(Length=100)] public string name {get;set;}="";
    [SugarColumn(Length=8)] public string channel {get;set;}="";
    [SugarColumn(Length=200)] public string subject {get;set;}="";
    [SugarColumn(ColumnDataType="text")] public string body {get;set;}="";
    public int version {get;set;}
    public long updated_at {get;set;}
}
[SugarTable("vnext_content_template_revisions")]
[SugarIndex("ux_vnext_template_revision",nameof(template_id),OrderByType.Asc,nameof(version),OrderByType.Asc,true)]
public sealed class ContentTemplateRevision {
    [SugarColumn(IsPrimaryKey=true)] public long id {get;set;}
    public long template_id {get;set;}
    [SugarColumn(Length=64)] public string tenant {get;set;}="";
    public int version {get;set;}
    [SugarColumn(Length=100)] public string name {get;set;}="";
    [SugarColumn(Length=8)] public string channel {get;set;}="";
    [SugarColumn(Length=200)] public string subject {get;set;}="";
    [SugarColumn(ColumnDataType="text")] public string body {get;set;}="";
    [SugarColumn(Length=64)] public string actor {get;set;}="";
    public long updated_at {get;set;}
}

