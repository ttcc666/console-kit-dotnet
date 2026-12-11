using ConsoleKit.Hosting;
using ConsoleKit.Tenancy;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 提供租户级字典大类与字典小类的联动查询、多列排序及增删改端点。
static class DictionaryEndpoints
{
    internal static void Map(WebApplication app,Store store)
    {
        var group=app.MapGroup("/api/t/{tenant}/dictionary").RequireAuthorization().WithTags("Dictionary");

        group.MapGet("/types",(HttpContext h,string tenant,[AsParameters] PageQuery query)=>
            With(h,tenant,(c,_,_)=>{
                if(ApiContract.ValidatePage(query) is { } invalid)return invalid;
                var items=DictionaryRepository.ListTypes(c,tenant,query);
                return ApiContract.Page(items,query);
            },store))
            .WithMetadata(ConfigurationSpecs.ListDictionaryTypes, new PermissionResourceMetadata("dictionary","tenant-permission","dictionary:read"));

        group.MapPost("/types",(HttpContext h,string tenant,DictionaryTypeInput input)=>{
            var code=(input.Code??"").Trim();var name=(input.Name??"").Trim();
            if(code.Length is <1 or >64)return ApiContract.Error(400,"字典大类编码应为 1–64 个字符。","configuration.invalid_dictionary_type_code");
            if(name.Length is <1 or >100)return ApiContract.Error(400,"字典大类名称应为 1–100 个字符。","configuration.invalid_dictionary_type_name");
            return WithWrite(h,tenant,(c,tx,a)=>{
                if(DictionaryRepository.TypeCodeExists(c,tx,tenant,code))return ApiContract.Error(409,"字典大类编码已存在。","configuration.dictionary_type_exists");
                var row=new DictionaryTypeRow{Tenant=tenant,Id=Key(),Code=code,Name=name,Description=input.Description?.Trim(),SortOrder=input.SortOrder??0,Active=input.Active==false?0:1};
                DictionaryRepository.InsertType(c,tx,row);
                Audit(c,tx,tenant,a.User,"dictionary_type.created",row.Id);
                return TypedResults.Created($"/api/t/{tenant}/dictionary/types/{row.Id}",new IdResult(row.Id));
            },store,lockScope:"dictionary");
        }).WithMetadata(ConfigurationSpecs.CreateDictionaryType, new PermissionResourceMetadata("dictionary","tenant-permission","dictionary:write"));

        group.MapPut("/types/{id}",(HttpContext h,string tenant,string id,DictionaryTypeInput input)=>{
            var code=(input.Code??"").Trim();var name=(input.Name??"").Trim();
            if(code.Length is <1 or >64)return ApiContract.Error(400,"字典大类编码应为 1–64 个字符。","configuration.invalid_dictionary_type_code");
            if(name.Length is <1 or >100)return ApiContract.Error(400,"字典大类名称应为 1–100 个字符。","configuration.invalid_dictionary_type_name");
            return WithWrite(h,tenant,(c,tx,a)=>{
                var existing=DictionaryRepository.FindType(c,tx,tenant,id);
                if(existing is null)return Results.NotFound();
                if(DictionaryRepository.TypeCodeExists(c,tx,tenant,code,id))return ApiContract.Error(409,"字典大类编码已存在。","configuration.dictionary_type_exists");
                existing.Code=code;existing.Name=name;existing.Description=input.Description?.Trim();existing.SortOrder=input.SortOrder??existing.SortOrder;existing.Active=input.Active==false?0:1;
                DictionaryRepository.UpdateType(c,tx,existing);
                Audit(c,tx,tenant,a.User,"dictionary_type.updated",id);
                return Results.NoContent();
            },store,lockScope:"dictionary");
        }).WithMetadata(ConfigurationSpecs.UpdateDictionaryType, new PermissionResourceMetadata("dictionary","tenant-permission","dictionary:write"));

        group.MapDelete("/types/{id}",(HttpContext h,string tenant,string id)=>
            WithWrite(h,tenant,(c,tx,a)=>{
                if(DictionaryRepository.HasItems(c,tx,tenant,id))return ApiContract.Error(409,"请先删除该大类下的字典小类。","configuration.dictionary_type_has_entries");
                if(!DictionaryRepository.DeleteType(c,tx,tenant,id))return Results.NotFound();
                Audit(c,tx,tenant,a.User,"dictionary_type.deleted",id);
                return Results.NoContent();
            },store,lockScope:"dictionary"))
            .WithMetadata(ConfigurationSpecs.DeleteDictionaryType, new PermissionResourceMetadata("dictionary","tenant-permission","dictionary:write"));

        group.MapGet("/items",(HttpContext h,string tenant,string? typeId,string? sort,[AsParameters] PageQuery query)=>
            With(h,tenant,(c,_,_)=>{
                if(ApiContract.ValidatePage(query) is { } invalid)return invalid;
                var items=DictionaryRepository.ListItems(c,tenant,typeId,sort,query);
                return ApiContract.Page(items,query);
            },store))
            .WithMetadata(ConfigurationSpecs.ListDictionaryItems, new PermissionResourceMetadata("dictionary","tenant-permission","dictionary:read"));

        group.MapPost("/items",(HttpContext h,string tenant,DictionaryItemInput input)=>{
            var typeId=(input.TypeId??"").Trim();var code=(input.Code??"").Trim();var label=(input.Label??"").Trim();
            if(typeId.Length==0)return ApiContract.Error(400,"请选择字典大类。","configuration.dictionary_type_required");
            if(code.Length is <1 or >80)return ApiContract.Error(400,"字典小类编码应为 1–80 个字符。","configuration.invalid_dictionary_entry_code");
            if(label.Length is <1 or >120)return ApiContract.Error(400,"字典小类名称应为 1–120 个字符。","configuration.invalid_dictionary_entry_label");
            return WithWrite(h,tenant,(c,tx,a)=>{
                if(DictionaryRepository.FindType(c,tx,tenant,typeId) is null)return ApiContract.Error(400,"所属字典大类不存在。","configuration.dictionary_type_not_found");
                if(DictionaryRepository.ItemCodeExists(c,tx,tenant,typeId,code))return ApiContract.Error(409,"同一大类下小类编码已存在。","configuration.dictionary_entry_exists");
                var row=new DictionaryItemRow{Tenant=tenant,Id=Key(),TypeId=typeId,Code=code,Label=label,Value=input.Value?.Trim(),SortOrder=input.SortOrder??0,Active=input.Active==false?0:1};
                DictionaryRepository.InsertItem(c,tx,row);
                Audit(c,tx,tenant,a.User,"dictionary_item.created",row.Id);
                return TypedResults.Created($"/api/t/{tenant}/dictionary/items/{row.Id}",new IdResult(row.Id));
            },store,lockScope:"dictionary");
        }).WithMetadata(ConfigurationSpecs.CreateDictionaryItem, new PermissionResourceMetadata("dictionary","tenant-permission","dictionary:write"));

        group.MapPut("/items/{id}",(HttpContext h,string tenant,string id,DictionaryItemInput input)=>{
            var typeId=(input.TypeId??"").Trim();var code=(input.Code??"").Trim();var label=(input.Label??"").Trim();
            if(typeId.Length==0)return ApiContract.Error(400,"请选择字典大类。","configuration.dictionary_type_required");
            if(code.Length is <1 or >80)return ApiContract.Error(400,"字典小类编码应为 1–80 个字符。","configuration.invalid_dictionary_entry_code");
            if(label.Length is <1 or >120)return ApiContract.Error(400,"字典小类名称应为 1–120 个字符。","configuration.invalid_dictionary_entry_label");
            return WithWrite(h,tenant,(c,tx,a)=>{
                var existing=DictionaryRepository.FindItem(c,tx,tenant,id);
                if(existing is null)return Results.NotFound();
                if(DictionaryRepository.FindType(c,tx,tenant,typeId) is null)return ApiContract.Error(400,"所属字典大类不存在。","configuration.dictionary_type_not_found");
                if(DictionaryRepository.ItemCodeExists(c,tx,tenant,typeId,code,id))return ApiContract.Error(409,"同一大类下小类编码已存在。","configuration.dictionary_entry_exists");
                existing.TypeId=typeId;existing.Code=code;existing.Label=label;existing.Value=input.Value?.Trim();existing.SortOrder=input.SortOrder??existing.SortOrder;existing.Active=input.Active==false?0:1;
                DictionaryRepository.UpdateItem(c,tx,existing);
                Audit(c,tx,tenant,a.User,"dictionary_item.updated",id);
                return Results.NoContent();
            },store,lockScope:"dictionary");
        }).WithMetadata(ConfigurationSpecs.UpdateDictionaryItem, new PermissionResourceMetadata("dictionary","tenant-permission","dictionary:write"));

        group.MapDelete("/items/{id}",(HttpContext h,string tenant,string id)=>
            WithWrite(h,tenant,(c,tx,a)=>{
                if(!DictionaryRepository.DeleteItem(c,tx,tenant,id))return Results.NotFound();
                Audit(c,tx,tenant,a.User,"dictionary_item.deleted",id);
                return Results.NoContent();
            },store,lockScope:"dictionary"))
            .WithMetadata(ConfigurationSpecs.DeleteDictionaryItem, new PermissionResourceMetadata("dictionary","tenant-permission","dictionary:write"));
    }

    internal sealed record DictionaryTypeInput(string? Code,string? Name,string? Description=null,int? SortOrder=null,bool? Active=null);
    internal sealed record DictionaryItemInput(string? TypeId,string? Code,string? Label,string? Value=null,int? SortOrder=null,bool? Active=null);
}
