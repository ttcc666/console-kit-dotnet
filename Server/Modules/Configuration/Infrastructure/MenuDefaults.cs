using System.Data.Common;
using ConsoleKit.Tenancy;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

internal static class MenuDefaults
{
    internal static readonly Dictionary<string,string> TenantPages=PublishedPages.Tenant.ToDictionary(p=>p.Key,p=>p.Value.Label);
    internal static readonly Dictionary<string,string> PlatformPages=PublishedPages.Platform.ToDictionary(p=>p.Key,p=>p.Value.Label);
    internal static Dictionary<string,string> Pages(string scope)=>scope==SharedScopes.Platform?PlatformPages:TenantPages;

    internal static MigrationSpec Migration()
    {
        var schema=MigrationRegistry.NewTable<PlatformMenuNodeRow>(34,"persist-navigation");
        return schema with {Mode="extend-and-seed-menu-trees",ExtendedTable=new("menu_nodes","icon:text,label_key:text,labels_json:text","t,id"),Apply=store=>{
            schema.Apply(store);
            using var client=store.CreateOrmClient();
            var columns=client.DbMaintenance.GetColumnInfosByTableName("menu_nodes",false).Select(x=>x.DbColumnName).ToHashSet();
            using var c=store.Open();
            using var tx=c.BeginTransaction();
            MigrationIndexes.ExtendMenuNodes(c,tx,columns);
            Seed(c,tx,MenuRepository.Platform);
            foreach(var tenant in TenantIds(c,tx))Seed(c,tx,tenant);
            tx.Commit();
        }};
    }

    internal static MigrationSpec SettingsMigration()
    {
        var schema=MigrationRegistry.NewTable<MenuNodeSettings>(35,"menu-node-settings");
        return schema with {Apply=store=>{
            schema.Apply(store);
            using var c=store.Open();
            using var tx=c.BeginTransaction();
            var scope=MenuRepository.Platform;
            if(!MenuRepository.StoredRows(c,tx,scope).Any(row=>row.kind=="menu" && row.route_key=="profile"))
                MenuRepository.Save(c,tx,new(){t=scope,id=Key(),kind="menu",route_key="profile",
                    label=PlatformPages["profile"],label_key="nav.profile",sort_order=100,visible=0},true);
            tx.Commit();
        }};
    }

    internal static MigrationSpec PlatformSecurityMenuMigration() => new(69, "seed-platform-security-menu", "seed-platform-menu", [], store =>
    {
        using var c = store.Open();
        using var tx = c.BeginTransaction();
        var rows = MenuRepository.StoredRows(c, tx, MenuRepository.Platform);
        if (!rows.Any(r => r.kind == "menu" && r.route_key == "platform-security"))
        {
            var parent = rows.FirstOrDefault(r => r.kind == "directory" && (r.label_key == "nav.platform" || r.label == "平台管理"))?.id;
            MenuRepository.Save(c, tx, new()
            {
                t = MenuRepository.Platform,
                id = Key(),
                kind = "menu",
                route_key = "platform-security",
                label = PlatformPages["platform-security"],
                label_key = "nav.platform-security",
                icon = "ShieldCheck",
                parent_id = parent,
                sort_order = rows.Where(r => r.parent_id == parent).Select(r => r.sort_order).DefaultIfEmpty(0).Max() + 1,
                visible = 1
            }, true);
        }
        tx.Commit();
    });

    internal static void Seed(DbConnection c,DbTransaction tx,string scope)
    {
        var present=MenuRepository.StoredRows(c,tx,scope).Where(n=>n.kind=="menu").Select(n=>n.route_key).ToHashSet();
        var labels=Pages(scope);
        (string? Directory,string? LabelKey,string[] Keys)[] groups=scope==MenuRepository.Platform
            ? [(null,null,["tenant-picker","platform-menus"]),("平台管理","nav.platform",["tenants","tenant-packages","users","regions","api-endpoints","cache","monitor","access","platform-security"]),("工具","nav.tools",["integrations","docs"])]
            : [(null,null,["overview","menus"]),("组织与权限","nav.group-organization",["members","member-center","roles","role-groups","departments","positions","directory","permissions"]),
               ("通知与公告","nav.group-messages",["inbox","announcements","notify","message-categories","templates"]),("数据与文件","nav.group-resources",["dictionary","files","transfers"]),
               ("系统设置","nav.group-settings",["config","localization"]),("运维与审计","nav.group-operations",["jobs","audit","online","access-logs","failures"])];
        var groupOrder=0;
        foreach(var (directory,labelKey,keys) in groups)
        {
            groupOrder+=10;
            var missing=keys.Where(key=>!present.Contains(key)).ToArray();
            if(missing.Length==0)continue;
            string? parent=null;
            if(directory is not null)
            {
                parent=Key();
                MenuRepository.Save(c,tx,new(){t=scope,id=parent,label=directory,label_key=labelKey,kind="directory",sort_order=groupOrder,visible=1},true);
            }
            foreach(var key in missing)
                MenuRepository.Save(c,tx,new(){t=scope,id=Key(),kind="menu",label=labels[key],route_key=key,
                    label_key="nav."+(key=="overview"?"dashboard":key),icon=key switch {"overview" or "tenant-picker"=>"home","users"=>"users","monitor"=>"activity","docs"=>"file","tenants"=>"folder",_=>null},
                    parent_id=parent,sort_order=Array.IndexOf(keys,key)+1,visible=1},true);
        }
    }
}
