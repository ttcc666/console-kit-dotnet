using System.Data.Common;
using System.Text.Json;
using ConsoleKit.Tenancy;
using SqlSugar;
using Node = ConsoleKit.Configuration.MenuNodeContract;
using static ConsoleKit.Infrastructure.Persistence.Store;
using ConsoleKit.Infrastructure.Foundation;

namespace ConsoleKit.Configuration;

[SugarTable("menu_template_bindings")]
internal sealed class MenuTemplateBinding
{
    [SugarColumn(IsPrimaryKey=true)] public string scope {get;set;}="";
    [SugarColumn(IsPrimaryKey=true)] public string template_id {get;set;}="";
    public string local_id {get;set;}="";
    public string state {get;set;}="";
    [SugarColumn(ColumnDataType="text",IsNullable=true)] public string? snapshot {get;set;}
}

[SugarTable("menu_template_nodes")]
internal sealed class MenuTemplateNodeRow : MenuNodeRow { }

internal static class MenuTemplates
{
    internal const string Draft=SharedScopes.Draft;
    const string Published=SharedScopes.Published;

    static Node[] Nodes(DbConnection c,DbTransaction tx,string scope)=>MenuRepository.Stored(c,tx,scope).OrderBy(n=>n.Id).ToArray();

    static MenuTemplateBinding[] Bindings(DbConnection c,DbTransaction tx,string scope)=>
        Orm(c,tx).Queryable<MenuTemplateBinding>().Where(b=>b.scope==scope).OrderBy(b=>b.template_id).ToList().ToArray();

    static void Insert(DbConnection c,DbTransaction tx,string scope,string source,string local,string state,string? snapshot=null)=>
        Orm(c,tx).Insertable(new MenuTemplateBinding{scope=scope,template_id=source,local_id=local,state=state,snapshot=snapshot}).ExecuteCommand();

    static void Snapshot(DbConnection c,DbTransaction tx,Node[] draft)
    {
        Orm(c,tx).Deleteable<MenuTemplateBinding>().Where(b=>b.scope==Published).ExecuteCommand();
        foreach(var node in draft)
            Insert(c,tx,Published,node.Id,node.Id,"published",JsonSerializer.Serialize(node));
    }

    static Node Translate(Node node,string id,string? parent)=>node with {Id=id,ParentId=parent};

    static bool NodesEqual(Node a,Node b)=>
        (a with {Labels=null})==(b with {Labels=null}) && Node.LabelsEqual(a.Labels,b.Labels);

    static void SeedActions(DbConnection c,DbTransaction tx,string scope)
    {
        var nodes=Nodes(c,tx,scope);
        var existing=nodes.Where(n=>n.Kind=="button").Select(n=>(n.ParentId,n.Permission)).ToHashSet();
        foreach(var menu in nodes.Where(n=>n.Kind=="menu"&&n.ComponentKey is not null))
        {
            var actions=PublishedPages.Get(scope,menu.ComponentKey!)?.Actions??[];
            for(var index=0;index<actions.Length;index++)
            {
                var action=actions[index];
                if(existing.Add((menu.Id,action.Key)))
                    Save(c,tx,scope,new Node(Key(),"button",action.Label,menu.Id,menu.ComponentKey,action.Key,index,true,LabelKey:$"pageAction.{menu.ComponentKey}.{action.Key}"),true);
            }
        }
    }

    static void Save(DbConnection c,DbTransaction tx,string scope,Node node,bool create)
    {
        var labelsJson=node.Labels is {Count:>0}?JsonSerializer.Serialize(node.Labels):null;
        MenuRepository.Save(c,tx,new MenuNodeRow{t=scope,id=node.Id,kind=node.Kind,label=node.Label,label_key=node.LabelKey,labels_json=labelsJson,
            icon=node.Icon,parent_id=node.ParentId,route_key=node.Kind=="menu"?node.RoutePath:node.RouteKey,permission=node.Permission,
            sort_order=node.Order,visible=node.Visible?1:0},create);
        MenuRepository.SaveSettings(c,tx,new MenuNodeSettings{t=scope,id=node.Id,component_key=node.RouteKey,
            enabled=node.Enabled?1:0,version=node.Version});
    }

    internal static MigrationSpec Migration()
    {
        var schema=MigrationRegistry.NewTable<MenuTemplateBinding>(36,"tenant-menu-templates");
        var nodes=MigrationRegistry.NewTable<MenuTemplateNodeRow>(36,"tenant-menu-templates");
        return schema with {Tables=[..schema.Tables,..nodes.Tables],Apply=store=>{
            schema.Apply(store);
            nodes.Apply(store);
            using var c=store.Open();
            using var tx=c.BeginTransaction();
            // The snapshot and tenant bindings commit together, before the migration ledger entry.
            if(Orm(c,tx).Queryable<MenuTemplateBinding>().Any(b=>b.scope==Published))return;
            MenuDefaults.Seed(c,tx,Draft);
            SeedActions(c,tx,MenuRepository.Platform);
            SeedActions(c,tx,Draft);
            var draft=Nodes(c,tx,Draft);
            Snapshot(c,tx,draft);
            foreach(var tenant in TenantIds(c,tx))
            {
                SeedActions(c,tx,tenant);
                var local=Nodes(c,tx,tenant);
                var map=new Dictionary<string,Node>();
                foreach(var source in draft.OrderBy(n=>n.Kind=="button"))
                {
                    var candidates=local.Where(n=>n.Kind==source.Kind && (source.Kind switch{
                        "directory"=>n.LabelKey==source.LabelKey,
                        "button"=>n.Permission==source.Permission&&source.ParentId is not null&&n.ParentId==map.GetValueOrDefault(source.ParentId)?.Id,
                        _=>n.RoutePath==source.RoutePath
                    })).Take(2).ToArray();
                    if(candidates.Length==1)map.Add(source.Id,candidates[0]);
                }
                foreach(var source in draft)
                {
                    if(!map.TryGetValue(source.Id,out var existing))
                    {
                        Insert(c,tx,tenant,source.Id,Key(),"deleted");
                        continue;
                    }
                    var parent=source.ParentId is null?null:map.GetValueOrDefault(source.ParentId)?.Id;
                    var expected=Translate(source,existing.Id,parent);
                    // Version 34 preserved its label key only while the factory title was unchanged.
                    if(expected.LabelKey is not null && expected.LabelKey==existing.LabelKey)
                        expected=expected with {Label=existing.Label};
                    var inherited=NodesEqual(expected,existing);
                    Insert(c,tx,tenant,source.Id,existing.Id,inherited?"inherited":"overridden");
                }
            }
            tx.Commit();
        }};
    }

    internal static void Initialize(DbConnection c,DbTransaction tx,string tenant)
    {
        Lock(c,tx,SharedLocks.MenuPublication);
        var published=Bindings(c,tx,Published).Select(b=>JsonSerializer.Deserialize<Node>(b.snapshot!)!).ToArray();
        var ids=published.ToDictionary(n=>n.Id,_=>Key());
        foreach(var node in published)
        {
            Save(c,tx,tenant,Translate(node,ids[node.Id],node.ParentId is null?null:ids[node.ParentId]),true);
            Insert(c,tx,tenant,node.Id,ids[node.Id],"inherited");
        }
    }

    internal static void Changed(DbConnection c,DbTransaction tx,string scope,string id,bool deleted)
    {
        if(scope is Draft or MenuRepository.Platform)return;
        Orm(c,tx).Updateable<MenuTemplateBinding>().SetColumns(b=>b.state==(deleted?"deleted":"overridden"))
            .Where(b=>b.scope==scope&&b.local_id==id).ExecuteCommand();
    }

    internal sealed record Impact(string Tenant,int Added,int Updated,int Removed,int Preserved,string[] Roles,string[] Conflicts);
    internal sealed record Preview(string Version,Impact[] Tenants);

    internal static Preview Prepare(DbConnection c,DbTransaction tx,string? publishingActor=null)
    {
        var apply=publishingActor is not null;
        var draft=Nodes(c,tx,Draft);
        var published=Bindings(c,tx,Published).ToDictionary(b=>b.template_id,b=>b.snapshot);
        var stamp=new List<string>{JsonSerializer.Serialize(draft),JsonSerializer.Serialize(published)};
        var impacts=new List<Impact>();
        foreach(var tenant in TenantIds(c,tx))
        {
            var bindings=Bindings(c,tx,tenant);
            var local=Nodes(c,tx,tenant);
            stamp.Add(JsonSerializer.Serialize(new{tenant,bindings,local}));
            var bySource=bindings.ToDictionary(b=>b.template_id);
            var ids=bindings.ToDictionary(b=>b.template_id,b=>b.local_id);
            foreach(var node in draft.Where(n=>!ids.ContainsKey(n.Id)))ids.Add(node.Id,apply?Key():"draft-"+node.Id);
            var final=local.ToDictionary(n=>n.Id);
            var writes=new List<(Node Row,bool Create,string Source)>();
            var deletes=new List<MenuTemplateBinding>();
            var conflicts=new List<string>();
            var kept=0;
            foreach(var node in draft)
            {
                var binding=bySource.GetValueOrDefault(node.Id);
                if(binding is not null && binding.state!="inherited"){kept++;continue;}
                if(binding is not null && published.GetValueOrDefault(node.Id) is { } snap &&
                    JsonSerializer.Deserialize<Node>(snap) is { } prevSnap && NodesEqual(prevSnap,node))continue;
                var next=Translate(node,ids[node.Id],node.ParentId is null?null:ids[node.ParentId]);
                if(binding is not null && final.TryGetValue(next.Id,out var previous))
                    next=next with {Version=previous.Version+1};
                final[next.Id]=next;
                writes.Add((next,binding is null,node.Id));
            }
            foreach(var binding in bindings.Where(b=>!draft.Any(n=>n.Id==b.template_id)))
            {
                if(binding.state=="inherited"){final.Remove(binding.local_id);deletes.Add(binding);}
                else kept++;
            }
            foreach(var row in final.Values)
            {
                var ancestors=new HashSet<string>{row.Id};
                var cursor=row;
                while(cursor.ParentId is string parent)
                {
                    if(!final.TryGetValue(parent,out var ancestor)||!ancestors.Add(parent)||ancestors.Count>21)
                    {conflicts.Add(row.Label+" 的上级节点已删除、成环或超过层级限制");break;}
                    cursor=ancestor;
                }
            }
            foreach(var dup in final.Values.Where(n=>n.Kind=="menu").GroupBy(n=>n.RoutePath).Where(g=>g.Count()>1))
                conflicts.Add("重复路径 "+dup.Key);
            if(final.Count>550)conflicts.Add("节点超过 550 个");
            var assignments=RoleAssignments(c,tx,tenant);
            var affected=writes.Select(w=>w.Row.Id).Concat(deletes.Select(d=>d.local_id)).ToHashSet();
            var sensitive=writes.Where(w=>!w.Create).Where(w=>{
                var old=local.Single(n=>n.Id==w.Row.Id);
                return old.ComponentKey!=w.Row.ComponentKey||old.Permission!=w.Row.Permission||
                    old.ParentId!=w.Row.ParentId||(!old.Enabled&&w.Row.Enabled);
            }).Select(w=>w.Row.Id).ToHashSet();
            var roles=new HashSet<string>();
            var localById=local.ToDictionary(n=>n.Id);
            foreach(var node in local)
            {
                var inheritedChange=false;
                var capabilityChange=false;
                var visited=new HashSet<string>();
                for(Node? p=node;p is not null && visited.Add(p.Id);p=p.ParentId is null?null:localById.GetValueOrDefault(p.ParentId))
                {
                    inheritedChange|=affected.Contains(p.Id);
                    capabilityChange|=sensitive.Contains(p.Id);
                }
                if(!inheritedChange)continue;
                roles.UnionWith(assignments[node.Id]);
                if(capabilityChange && assignments.Contains(node.Id))conflicts.Add(node.Label+" 的授权范围将改变，请先在该租户核对并撤销关联授权。");
            }
            var roleNames=Roles(c,tx,tenant).Where(r=>roles.Contains(r.Key))
                .OrderBy(r=>r.Key).Select(r=>r.Label+" ("+r.Key+")").ToArray();
            stamp.Add(JsonSerializer.Serialize(assignments.OrderBy(g=>g.Key).Select(g=>new {node=g.Key,roles=g.Order()})));
            impacts.Add(new(tenant,writes.Count(w=>w.Create),writes.Count(w=>!w.Create),deletes.Count,kept,roleNames,conflicts.Distinct().ToArray()));
            if(!apply)continue;
            if(conflicts.Count>0)throw new InvalidOperationException("菜单发布预览存在冲突。");
            // Release paths that move in this transaction before assigning any destination.
            // A draft can swap two existing paths using an intermediate name before publication.
            foreach(var write in writes.Where(w=>!w.Create && w.Row.Kind=="menu" && localById[w.Row.Id].RoutePath!=w.Row.RoutePath))
            {
                var temporaryPath=":"+write.Row.Id;
                Orm(c,tx).Updateable<MenuNodeRow>().SetColumns(n=>n.route_key==temporaryPath)
                    .Where(n=>n.t==tenant&&n.id==write.Row.Id).ExecuteCommand();
            }
            foreach(var role in deletes.SelectMany(d=>assignments[d.local_id]).Distinct())
                ResourceRevision.Advance(c,tx,tenant,"roles",role,publishingActor!);
            foreach(var binding in deletes)
            {
                DeleteRoleMenuNode(c,tx,tenant,binding.local_id);
                MenuRepository.Delete(c,tx,tenant,binding.local_id);
                Orm(c,tx).Deleteable<MenuTemplateBinding>().Where(b=>b.scope==tenant&&b.template_id==binding.template_id).ExecuteCommand();
            }
            foreach(var write in writes)
            {
                Save(c,tx,tenant,write.Row,write.Create);
                if(write.Create)Insert(c,tx,tenant,write.Source,write.Row.Id,"inherited");
            }
        }
        if(apply)Snapshot(c,tx,draft);
        return new(Digest(string.Join("\n",stamp)),impacts.ToArray());
    }
}
