using System.Text.Json;
using ConsoleKit.Configuration;

namespace ConsoleKit.Files;

// 将字典 JSON 记录投影为表格行；启用标志使用文本列，以便 CSV 和 XLSX 往返。
public sealed class DictionarySheetRow {
    public string Group {get;set;}="";
    public string Key {get;set;}="";
    public string Label {get;set;}="";
    // Represent as a text column for clean CSV and XLSX round-trips.
    public string Active {get;set;}="true";
}

static partial class DictionaryTransfer {
    /// <summary>从租户字典读取导出行，将 JSON 里的启用状态映射为文本列。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="max">调用方允许的最大处理量。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取；省略时为 null。</param>
    /// <returns>供工作簿导出的分组、键、标签与启用状态行，最多 max 行。</returns>
    public static List<DictionarySheetRow> RowsToExport(System.Data.Common.DbConnection c,string t,int max,System.Data.Common.DbTransaction? tx=null)
        =>ConfigurationExchange.DictionaryDocuments(c,tx,t,max)
        .Select(r=>{
            var j=JsonSerializer.Deserialize<JsonElement>(r);
            return new DictionarySheetRow{Group=Get(j,"group"),Key=Get(j,"key"),Label=Get(j,"label"),
                Active=j.TryGetProperty("active",out var active)&&active.ValueKind==JsonValueKind.False?"false":"true"};
        }).ToList();
    /// <summary>从字典 JSON 对象读取字符串。</summary>
    /// <param name="j">要读取属性的 JSON 对象。</param>
    /// <param name="key">当前资源的业务键，按该键精确匹配。</param>
    /// <returns>匹配的文本，缺失或类型不符时为空字符串。</returns>
    static string Get(JsonElement j,string key)=>j.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
}
