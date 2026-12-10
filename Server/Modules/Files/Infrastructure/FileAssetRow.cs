using SqlSugar;

namespace ConsoleKit.Files;

// 在 file_assets 表行与领域对象之间转换，保留租户和文件状态。
[SugarTable("file_assets")]
internal sealed class FileAssetRow : ITenantRow
{
    [SugarColumn(ColumnName="t",IsPrimaryKey=true)] public string Tenant {get;set;}="";
    [SugarColumn(ColumnName="id",IsPrimaryKey=true)] public string Id {get;set;}="";
    [SugarColumn(ColumnName="provider")] public string Provider {get;set;}="";
    [SugarColumn(ColumnName="name")] public string Name {get;set;}="";
    [SugarColumn(ColumnName="bytes")] public long Bytes {get;set;}
    [SugarColumn(ColumnName="created")] public long Created {get;set;}
    [SugarColumn(ColumnName="actor")] public string Actor {get;set;}="";
    [SugarColumn(ColumnName="state")] public string State {get;set;}="";

    /// <summary>将数据库行还原为带状态的文件领域对象。</summary>
    /// <returns>与当前数据库行对应的文件资产。</returns>
    public FileAsset ToDomain()=>new(Tenant,Id,Provider,Name,Bytes,Created,Actor,State);
    /// <summary>将领域对象映射为存储表行，保留对象键所依据的租户及 ID。</summary>
    /// <param name="asset">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <returns>可写入文件资产表的记录。</returns>
    public static FileAssetRow FromDomain(FileAsset asset)=>new(){Tenant=asset.Tenant,Id=asset.Id,
        Provider=asset.Provider,Name=asset.Name,Bytes=asset.Size,Created=asset.Created,Actor=asset.Actor,State=asset.State};
}

[SugarTable("members")]
internal sealed class FileMemberDepartmentRow
{
    [SugarColumn(ColumnName="t",IsPrimaryKey=true)] public string Tenant {get;set;}="";
    [SugarColumn(ColumnName="u",IsPrimaryKey=true)] public string UserId {get;set;}="";
    [SugarColumn(ColumnName="department",IsNullable=true)] public string? Department {get;set;}
}
