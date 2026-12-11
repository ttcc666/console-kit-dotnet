using System.Data.Common;
using ConsoleKit.Configuration;
using ConsoleKit.Infrastructure.Foundation;
using Magicodes.IE.IO;

namespace ConsoleKit.Files;

static partial class TransferCenter
{
    abstract record Resource(string Key,string Label,string Permission,string[] Columns)
    {
        public abstract string LocalizedLabel(string uiLocale);
        public abstract string[] LocalizedColumns(string uiLocale);
        public IEnumerable<string[]> AcceptedHeaders()=>SharedResource.SupportedLocales.Select(x=>LocalizedColumns(x.Key));
        public abstract string? Normalize(TransferSourceRow source,string uiLocale,out NormalRow? output);
        public abstract Dictionary<string,ConfigurationExchange.Existing> Current(DbConnection c,DbTransaction? tx,string tenant,IEnumerable<string> keys);
        public abstract IEnumerable<TransferSourceRow> ReadRows(Stream stream);
        public abstract IResult Export(DbConnection c,DbTransaction? tx,string tenant,string format,int max,string uiLocale);
        public abstract void Commit(DbConnection c,DbTransaction tx,string tenant,string actor,List<NormalRow> normalized,Dictionary<string,ConfigurationExchange.Existing> current,SnowflakeId ids,CancellationToken cancellation);
        public virtual (string Message,string Code)? CapacityError(DbConnection c,DbTransaction? tx,string tenant,int create,string uiLocale)=>null;
    }

    sealed record DictionaryResource():Resource("dictionary","数据字典","dictionary",["Group","Key","Label","Active"])
    {
        public override string LocalizedLabel(string uiLocale)=>SharedResource.Get(uiLocale,"transfer.provider.dictionary");
        public override string[] LocalizedColumns(string uiLocale)=>[
            SharedResource.Get(uiLocale,"transfer.dictionary.group"),
            SharedResource.Get(uiLocale,"transfer.dictionary.key"),
            SharedResource.Get(uiLocale,"transfer.dictionary.label"),
            SharedResource.Get(uiLocale,"transfer.dictionary.active")];
        public override string? Normalize(TransferSourceRow source,string uiLocale,out NormalRow? output)
        {
            output=null;
            var v=source.Cells;
            var group=v[0].Trim();var k=v[1].Trim();var label=v[2].Trim();var active=v[3].Trim();
            if(!ConfigurationExchange.ValidDictionaryGroup(group))return SharedResource.Get(uiLocale,"transfer.error.dict_group");
            if(!ConfigurationExchange.ValidDictionaryKey(k))return SharedResource.Get(uiLocale,"transfer.error.dict_key");
            if(!ConfigurationExchange.ValidDictionaryLabel(label))return SharedResource.Get(uiLocale,"transfer.error.dict_label");
            bool state=active=="1";
            if(active is not ("1" or "0")&&!bool.TryParse(active,out state))return SharedResource.Get(uiLocale,"transfer.error.dict_active");
            output=new(source.Line,group+"/"+k,[group,k,label,state?"true":"false"],null);return null;
        }
        public override Dictionary<string,ConfigurationExchange.Existing> Current(DbConnection c,DbTransaction? tx,string tenant,IEnumerable<string> keys)
            =>ConfigurationExchange.CurrentDictionary(c,tx,tenant,keys);
        public override IEnumerable<TransferSourceRow> ReadRows(Stream stream)
            =>TransferFileCodec.ReadSheet<DictionarySheetRow>(stream,Columns,AcceptedHeaders()).Select((r,i)=>new TransferSourceRow(i+2,[r.Group??"",r.Key??"",r.Label??"",r.Active??""]));
        public override IResult Export(DbConnection c,DbTransaction? tx,string tenant,string format,int max,string uiLocale)
        {
            var rows=DictionaryTransfer.RowsToExport(c,tenant,max+1,tx);
            if(rows.Count>max)return ApiContract.Error(413,$"导出超过 {max} 行。","files.transfer_export_rows_limit",args:new Dictionary<string,object?>{["maxRows"]=max});
            var headers=LocalizedColumns(uiLocale);
            if(format=="xlsx")return Spreadsheet(Xlsx.ToBytes(rows,profile=>profile.Sheet(LocalizedLabel(uiLocale))
                .Column(x=>x.Group,col=>col.WithName(headers[0]))
                .Column(x=>x.Key,col=>col.WithName(headers[1]))
                .Column(x=>x.Label,col=>col.WithName(headers[2]))
                .Column(x=>x.Active,col=>col.WithName(headers[3]))),Key);
            return Results.File(TransferFileCodec.Csv(headers,rows.Select(v=>new[]{v.Group,v.Key,v.Label,v.Active})),"text/csv; charset=utf-8",Key+".csv");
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
        public override string LocalizedLabel(string uiLocale)=>SharedResource.Get(uiLocale,"transfer.provider.localization");
        public override string[] LocalizedColumns(string uiLocale)=>[
            SharedResource.Get(uiLocale,"transfer.localization.locale"),
            SharedResource.Get(uiLocale,"transfer.localization.key"),
            SharedResource.Get(uiLocale,"transfer.localization.value")];
        public override string? Normalize(TransferSourceRow source,string uiLocale,out NormalRow? output)
        {
            output=null;
            var v=source.Cells;
            var locale=v[0].Trim();var key=v[1].Trim();var value=v[2];
            if(ConfigurationExchange.ValidateOverride(locale,key,value) is {} error)
                return error switch
                {
                    "不支持此语言。" => SharedResource.Get(uiLocale,"transfer.error.override_locale"),
                    var s when s.StartsWith("消息键",StringComparison.Ordinal) => SharedResource.Get(uiLocale,"transfer.error.override_key"),
                    _ => SharedResource.Get(uiLocale,"transfer.error.override_value")
                };
            output=new(source.Line,locale+"/"+key,[locale,key,value],null);return null;
        }
        public override Dictionary<string,ConfigurationExchange.Existing> Current(DbConnection c,DbTransaction? tx,string tenant,IEnumerable<string> keys)
            =>ConfigurationExchange.CurrentLocalization(c,tx,tenant,keys);
        public override IEnumerable<TransferSourceRow> ReadRows(Stream stream)
            =>TransferFileCodec.ReadSheet<ConfigurationExchange.LocalizationSheetRow>(stream,Columns,AcceptedHeaders()).Select((r,i)=>new TransferSourceRow(i+2,[r.Locale??"",r.Key??"",r.Value??""]));
        public override IResult Export(DbConnection c,DbTransaction? tx,string tenant,string format,int max,string uiLocale)
        {
            var data=ConfigurationExchange.ExportOverrides(c,tx,tenant,max+1);
            if(data.Count>max)return ApiContract.Error(413,$"导出超过 {max} 行。","files.transfer_export_rows_limit",args:new Dictionary<string,object?>{["maxRows"]=max});
            var headers=LocalizedColumns(uiLocale);
            if(format=="xlsx")return Spreadsheet(Xlsx.ToBytes(data,profile=>profile.Sheet(LocalizedLabel(uiLocale))
                .Column(x=>x.Locale,col=>col.WithName(headers[0]))
                .Column(x=>x.Key,col=>col.WithName(headers[1]))
                .Column(x=>x.Value,col=>col.WithName(headers[2]))),Key);
            return Results.File(TransferFileCodec.Csv(headers,data.Select(v=>new[]{v.Locale,v.Key,v.Value})),"text/csv; charset=utf-8",Key+".csv");
        }
        public override void Commit(DbConnection c,DbTransaction tx,string tenant,string actor,List<NormalRow> normalized,Dictionary<string,ConfigurationExchange.Existing> current,SnowflakeId ids,CancellationToken cancellation)
        {
            ConfigurationExchange.ImportOverrides(c,tx,tenant,normalized.Select(x=>(x.Cells,current.GetValueOrDefault(x.Key)?.id)),ids,cancellation);
        }
        public override (string Message,string Code)? CapacityError(DbConnection c,DbTransaction? tx,string tenant,int create,string uiLocale)
            =>ConfigurationExchange.OverrideCount(c,tx,tenant)+create>ConfigurationExchange.OverrideLimit
                ?(SharedResource.Get(uiLocale,"transfer.error.override_limit"),"configuration.override_limit_reached")
                :null;
    }
}
