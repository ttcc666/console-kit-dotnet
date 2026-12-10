using System.Data.Common;
using System.Text.Json;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 维护全国行政区划地区数据，支持启停、热门标记及一键同步。
[SugarTable("regions")]
internal sealed class RegionRow
{
    [SugarColumn(ColumnName="code",IsPrimaryKey=true,Length=24)] public string Code {get;set;}="";
    [SugarColumn(ColumnName="parent_code",IsNullable=true,Length=24)] public string? ParentCode {get;set;}
    [SugarColumn(ColumnName="name",Length=80)] public string Name {get;set;}="";
    [SugarColumn(ColumnName="level")] public int Level {get;set;}=1;
    [SugarColumn(ColumnName="enabled")] public int Enabled {get;set;}=1;
    [SugarColumn(ColumnName="hot")] public int Hot {get;set;}
    [SugarColumn(ColumnName="sort_order")] public int SortOrder {get;set;}
}

internal sealed record RegionItem(string Code,string? ParentCode,string Name,int Level,bool Enabled,bool Hot,int SortOrder);

internal static class RegionRepository
{
    internal static List<RegionItem> List(DbConnection c,string? parentCode,int? level,bool? hotOnly,bool? enabledOnly,PageQuery page)
    {
        var term=page.Term;
        var hasParent=parentCode is not null;
        var rootOnly=hasParent && parentCode!.Length==0;
        return Orm(c).Queryable<RegionRow>()
            .WhereIF(rootOnly,x=>x.ParentCode==null||x.ParentCode=="")
            .WhereIF(hasParent&&!rootOnly,x=>x.ParentCode==parentCode)
            .WhereIF(level.HasValue,x=>x.Level==level!.Value)
            .WhereIF(hotOnly==true,x=>x.Hot==1)
            .WhereIF(enabledOnly==true,x=>x.Enabled==1)
            .WhereIF(term.Length>0,x=>SqlFunc.CharIndexNew(x.Name.ToLower(),term)>0||SqlFunc.CharIndexNew(x.Code.ToLower(),term)>0)
            .OrderBy(x=>x.SortOrder).OrderBy(x=>x.Code)
            .ReadPage(page)
            .ConvertAll(x=>new RegionItem(x.Code,x.ParentCode,x.Name,x.Level,x.Enabled!=0,x.Hot!=0,x.SortOrder));
    }

    internal static bool Update(DbConnection c,DbTransaction tx,string code,string? name,bool? enabled,bool? hot,int? sortOrder)
    {
        var orm=Orm(c,tx);
        var row=orm.Queryable<RegionRow>().Where(x=>x.Code==code).First();
        if(row is null)return false;
        if(!string.IsNullOrWhiteSpace(name))row.Name=name.Trim();
        if(enabled.HasValue)row.Enabled=enabled.Value?1:0;
        if(hot.HasValue)row.Hot=hot.Value?1:0;
        if(sortOrder.HasValue)row.SortOrder=sortOrder.Value;
        return orm.Updateable(row).Where(x=>x.Code==code).ExecuteCommand()>0;
    }

    internal static int UpsertBatch(DbConnection c,DbTransaction tx,IEnumerable<RegionRow> rows)
    {
        var orm=Orm(c,tx);
        var existing=orm.Queryable<RegionRow>().Select(x=>x.Code).ToList().ToHashSet(StringComparer.Ordinal);
        int count=0;
        var toInsert=new List<RegionRow>();
        foreach(var r in rows)
        {
            if(existing.Contains(r.Code))
            {
                orm.Updateable<RegionRow>().SetColumns(x=>new RegionRow{ParentCode=r.ParentCode,Name=r.Name,Level=r.Level,SortOrder=r.SortOrder})
                    .Where(x=>x.Code==r.Code).ExecuteCommand();
                count++;
            }
            else
            {
                toInsert.Add(r);
                existing.Add(r.Code);
                count++;
            }
        }
        if(toInsert.Count>0)orm.Insertable(toInsert).ExecuteCommand();
        return count;
    }

    /// <summary>同步全国行政区划数据：若配置了 Regions:SyncUrl 则优先拉取远端 JSON，否则使用内置全国省/直辖市/主要城市行政区划数据。</summary>
    internal static async Task<(int Synced,string Source)> SyncAsync(Store store,IConfiguration cfg,CancellationToken ct)
    {
        List<RegionRow>? remote=null;
        var syncUrl=cfg["Regions:SyncUrl"];
        if(!string.IsNullOrWhiteSpace(syncUrl)&&Uri.TryCreate(syncUrl,UriKind.Absolute,out var uri)&&(uri.Scheme=="https"||uri.Scheme=="http"))
        {
            try
            {
                using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(15)};
                var json=await http.GetStringAsync(uri,ct);
                var parsed=JsonSerializer.Deserialize<List<RegionRow>>(json,new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
                if(parsed is {Count:>0})remote=parsed;
            }
            catch { }
        }
        var rows=remote??BuiltInChinaRegions();
        using var c=store.Open();using var tx=c.BeginTransaction();
        Lock(c,tx,"platform:regions");
        var synced=UpsertBatch(c,tx,rows);
        tx.Commit();
        return (synced,remote is not null?"remote":"builtin-cn-divisions");
    }

    static List<RegionRow> BuiltInChinaRegions()
    {
        var list=new List<RegionRow>();
        int order=1;
        void Add(string code,string? parent,string name,int level,bool hot=false)
            =>list.Add(new RegionRow{Code=code,ParentCode=parent,Name=name,Level=level,Enabled=1,Hot=hot?1:0,SortOrder=order++});
        // 34 个省级行政区
        Add("110000",null,"北京市",1,true);
        Add("110100","110000","北京市",2,true);
        Add("110101","110100","东城区",3);Add("110102","110100","西城区",3);Add("110105","110100","朝阳区",3,true);Add("110108","110100","海淀区",3,true);
        Add("120000",null,"天津市",1);Add("120100","120000","天津市",2);Add("120101","120100","和平区",3);Add("120116","120100","滨海新区",3);
        Add("130000",null,"河北省",1);Add("130100","130000","石家庄市",2);Add("130200","130000","唐山市",2);
        Add("140000",null,"山西省",1);Add("140100","140000","太原市",2);
        Add("150000",null,"内蒙古自治区",1);Add("150100","150000","呼和浩特市",2);
        Add("210000",null,"辽宁省",1);Add("210100","210000","沈阳市",2);Add("210200","210000","大连市",2);
        Add("220000",null,"吉林省",1);Add("220100","220000","长春市",2);
        Add("230000",null,"黑龙江省",1);Add("230100","230000","哈尔滨市",2);
        Add("310000",null,"上海市",1,true);Add("310100","310000","上海市",2,true);Add("310101","310100","黄浦区",3);Add("310115","310100","浦东新区",3,true);
        Add("320000",null,"江苏省",1,true);Add("320100","320000","南京市",2,true);Add("320500","320000","苏州市",2,true);Add("320200","320000","无锡市",2);
        Add("330000",null,"浙江省",1,true);Add("330100","330000","杭州市",2,true);Add("330106","330100","西湖区",3);Add("330200","330000","宁波市",2);
        Add("340000",null,"安徽省",1);Add("340100","340000","合肥市",2);
        Add("350000",null,"福建省",1);Add("350100","350000","福州市",2);Add("350200","350000","厦门市",2);
        Add("360000",null,"江西省",1);Add("360100","360000","南昌市",2);
        Add("370000",null,"山东省",1);Add("370100","370000","济南市",2);Add("370200","370000","青岛市",2);
        Add("410000",null,"河南省",1);Add("410100","410000","郑州市",2);
        Add("420000",null,"湖北省",1);Add("420100","420000","武汉市",2,true);
        Add("430000",null,"湖南省",1);Add("430100","430000","长沙市",2);
        Add("440000",null,"广东省",1,true);Add("440100","440000","广州市",2,true);Add("440106","440100","天河区",3);Add("440300","440000","深圳市",2,true);Add("440305","440300","南山区",3,true);
        Add("450000",null,"广西壮族自治区",1);Add("450100","450000","南宁市",2);
        Add("460000",null,"海南省",1);Add("460100","460000","海口市",2);Add("460200","460000","三亚市",2);
        Add("500000",null,"重庆市",1);Add("500100","500000","重庆市",2);Add("500103","500100","渝中区",3);
        Add("510000",null,"四川省",1);Add("510100","510000","成都市",2,true);Add("510107","510100","武侯区",3);
        Add("520000",null,"贵州省",1);Add("520100","520000","贵阳市",2);
        Add("530000",null,"云南省",1);Add("530100","530000","昆明市",2);
        Add("540000",null,"西藏自治区",1);Add("540100","540000","拉萨市",2);
        Add("610000",null,"陕西省",1);Add("610100","610000","西安市",2,true);
        Add("620000",null,"甘肃省",1);Add("620100","620000","兰州市",2);
        Add("630000",null,"青海省",1);Add("630100","630000","西宁市",2);
        Add("640000",null,"宁夏回族自治区",1);Add("640100","640000","银川市",2);
        Add("650000",null,"新疆维吾尔自治区",1);Add("650100","650000","乌鲁木齐市",2);
        Add("710000",null,"台湾省",1);
        Add("810000",null,"香港特别行政区",1);
        Add("820000",null,"澳门特别行政区",1);
        return list;
    }
}
