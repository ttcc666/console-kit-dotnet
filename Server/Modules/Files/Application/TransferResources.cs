using System.Data.Common;
using ConsoleKit.Configuration;
using Magicodes.IE.IO;

namespace ConsoleKit.Files;

static partial class TransferCenter
{
    abstract record Resource(string Key,string Label,string Permission,string[] Columns)
    {
        public abstract string? Normalize(TransferSourceRow source,out NormalRow? output);
        public abstract Dictionary<string,ConfigurationExchange.Existing> Current(DbConnection c,DbTransaction? tx,string tenant,IEnumerable<string> keys);
        public abstract IEnumerable<TransferSourceRow> ReadRows(Stream stream);
        public abstract IResult Export(DbConnection c,DbTransaction? tx,string tenant,string format,int max);
        public abstract void Commit(DbConnection c,DbTransaction tx,string tenant,string actor,List<NormalRow> normalized,Dictionary<string,ConfigurationExchange.Existing> current,SnowflakeId ids,CancellationToken cancellation);
        public virtual string? CapacityError(DbConnection c,DbTransaction? tx,string tenant,int create)=>null;
    }

    sealed record DictionaryResource():Resource("dictionary","数据字典","dictionary",["Group","Key","Label","Active"])
    {
        public override string? Normalize(TransferSourceRow source,out NormalRow? output)
        {
            output=null;
            var v=source.Cells;
            var group=v[0].Trim();var k=v[1].Trim();var label=v[2].Trim();var active=v[3].Trim();
            if(!ConfigurationExchange.ValidDictionaryGroup(group))return "分组应为 1–50 字符，不得含控制字符。";
            if(!ConfigurationExchange.ValidDictionaryKey(k))return "键需要 1–60 个字母、数字、短横线或下划线。";
            if(!ConfigurationExchange.ValidDictionaryLabel(label))return "显示名称应为 1–120 字符，不得含控制字符。";
            bool state=active=="1";
            if(active is not ("1" or "0")&&!bool.TryParse(active,out state))return "启用值必须为 true、false、1 或 0。";
            output=new(source.Line,group+"/"+k,[group,k,label,state?"true":"false"],null);return null;
        }
        public override Dictionary<string,ConfigurationExchange.Existing> Current(DbConnection c,DbTransaction? tx,string tenant,IEnumerable<string> keys)
            =>ConfigurationExchange.CurrentDictionary(c,tx,tenant,keys);
        public override IEnumerable<TransferSourceRow> ReadRows(Stream stream)
            =>TransferFileCodec.ReadSheet<DictionarySheetRow>(stream,Columns).Select((r,i)=>new TransferSourceRow(i+2,[r.Group??"",r.Key??"",r.Label??"",r.Active??""]));
        public override IResult Export(DbConnection c,DbTransaction? tx,string tenant,string format,int max)
        {
            var rows=DictionaryTransfer.RowsToExport(c,tenant,max+1,tx);
            if(rows.Count>max)return ApiContract.Error(413,$"导出超过 {max} 行。");
            if(format=="xlsx")return Spreadsheet(Xlsx.ToBytes(rows),Key);
            return Results.File(TransferFileCodec.Csv(Columns,rows.Select(v=>new[]{v.Group,v.Key,v.Label,v.Active})),"text/csv; charset=utf-8",Key+".csv");
        }
        public override void Commit(DbConnection c,DbTransaction tx,string tenant,string actor,List<NormalRow> normalized,Dictionary<string,ConfigurationExchange.Existing> current,SnowflakeId ids,CancellationToken cancellation)
        {
            foreach(var item in normalized){
                cancellation.ThrowIfCancellationRequested();
                var v=item.Cells;
                ConfigurationExchange.WriteDictionary(c,tx,tenant,actor,item.Key,v[0],v[1],v[2],v[3]=="true",current.GetValueOrDefault(item.Key)?.id,ids);
            }
        }
    }

    sealed record LocalizationResource():Resource("localization","语言覆盖","config",["Locale","Key","Value"])
    {
        public override string? Normalize(TransferSourceRow source,out NormalRow? output)
        {
            output=null;
            var v=source.Cells;
            var locale=v[0].Trim();var key=v[1].Trim();var value=v[2];
            if(ConfigurationExchange.ValidateOverride(locale,key,value) is {} error)return error;
            output=new(source.Line,locale+"/"+key,[locale,key,value],null);return null;
        }
        public override Dictionary<string,ConfigurationExchange.Existing> Current(DbConnection c,DbTransaction? tx,string tenant,IEnumerable<string> keys)
            =>ConfigurationExchange.CurrentLocalization(c,tx,tenant,keys);
        public override IEnumerable<TransferSourceRow> ReadRows(Stream stream)
            =>TransferFileCodec.ReadSheet<ConfigurationExchange.LocalizationSheetRow>(stream,Columns).Select((r,i)=>new TransferSourceRow(i+2,[r.Locale??"",r.Key??"",r.Value??""]));
        public override IResult Export(DbConnection c,DbTransaction? tx,string tenant,string format,int max)
        {
            var data=ConfigurationExchange.ExportOverrides(c,tx,tenant,max+1);
            if(data.Count>max)return ApiContract.Error(413,$"导出超过 {max} 行。");
            if(format=="xlsx")return Spreadsheet(Xlsx.ToBytes(data),Key);
            return Results.File(TransferFileCodec.Csv(Columns,data.Select(v=>new[]{v.Locale,v.Key,v.Value})),"text/csv; charset=utf-8",Key+".csv");
        }
        public override void Commit(DbConnection c,DbTransaction tx,string tenant,string actor,List<NormalRow> normalized,Dictionary<string,ConfigurationExchange.Existing> current,SnowflakeId ids,CancellationToken cancellation)
        {
            ConfigurationExchange.ImportOverrides(c,tx,tenant,normalized.Select(x=>(x.Cells,current.GetValueOrDefault(x.Key)?.id)),ids,cancellation);
        }
        public override string? CapacityError(DbConnection c,DbTransaction? tx,string tenant,int create)
            =>ConfigurationExchange.OverrideCount(c,tx,tenant)+create>ConfigurationExchange.OverrideLimit?"此租户的语言覆盖已达上限。":null;
    }
}
