using System.Data.Common;
using System.Text.Json;
using static ConsoleKit.Infrastructure.Persistence.Store;
using ConsoleKit.Infrastructure.Foundation;
using ConsoleKit.Hosting;
using static ConsoleKit.Hosting.RequestJson;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Hosting.ConsoleResourceCatalog;
using ConsoleKit.Operations;
using ConsoleKit.Tenancy;
using Node = ConsoleKit.Configuration.MenuNodeContract;

namespace ConsoleKit.Configuration;

// 处理菜单节点的增删改及树结构校验，移动目录时也考虑其后代。
static class MenuEndpoints
{

    /// <summary>为租户注册菜单树读取、节点保存与删除操作。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app,Store db)
    {
        var group=app.MapGroup("/api/t/{tenant}").RequireAuthorization();
        // GET /menu-tree：按管理模式或成员实际权限返回菜单树。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；manage — 为 true 时请求管理视图，仍须具备相应权限。
        group.MapGet("/menu-tree",(HttpContext h,string tenant,bool? manage)=>With(h,tenant,(c,tx,a)=>{
            if(manage==true&&!a.Can("menus")&&!a.OperationIds.Contains("getMenuTree"))return Results.StatusCode(403);
            var nodes=MenuRepository.Stored(c,tx,tenant);
            var configureRoles=manage==true&&a.Owner;
            if(configureRoles)
            {
                var assignments=RoleAssignments(c,tx,tenant);
                var choices=RoleChoices(c,tx,tenant);
                nodes=nodes.Select(n=>choices.ContainsKey(n.Id)?n with {RoleIds=assignments[n.Id].Order().ToArray()}:n).ToArray();
            }
            var managedNodes=a.Package is null?nodes:nodes.Where(n=>a.Package.AllowsNode(n.Id,n.Kind,n.RouteKey,n.Permission)).ToArray();
            return Results.Ok(new{
                items=manage==true?managedNodes:VisibleTree(nodes,n=>Permitted(a,n)),
                accessibleItems=VisibleTree(nodes,n=>Permitted(a,n),false),
                routes=PublishedPages.Tenant.Values.Where(v=>(a.Package is null||a.Package.AllowsPage(v.Key))&&
                    (manage==true||CanOpen(a,v.Key)||nodes.Any(n=>n.RouteKey==v.Key&&a.NodeIds.Contains(n.Id)))).Select(PageChoice),
                roles=configureRoles?Roles(c,tx,tenant).Select(r=>new KeyLabel(r.Key,r.Label)).ToArray():[],
                operationIds=a.OperationIds.Order().ToArray(),manifestVersion=PublishedPages.Version,
                legacyOperationIds=a.LegacyOperationIds.Order().ToArray(),
                permissions=manage==true?Permissions():[]
            });
        },db))
            .WithMetadata(ConfigurationSpecs.GetMenuTree, new ConsoleKit.Tenancy.PermissionResourceMetadata("menus","tenant-member","@tenant-member"));
        // PUT /menu-tree/{nodeId}：创建或编辑节点，校验父链、深度、路由与权限。
        group.MapPut("/menu-tree/{nodeId}",(HttpContext h,string tenant,string nodeId,ConfigurationSpecs.MenuNodeInput data)
            =>WithWrite(h,tenant,(c,tx,a)=>a.Can("menus",true)?Upsert(c,tx,a.Tenant,a.User,nodeId,data):Results.StatusCode(403),db,lockScope:"menus"))
            .WithMetadata(ConfigurationSpecs.SaveMenuNode, new PermissionResourceMetadata("menus","tenant-permission","menus:write"));
        // DELETE /menu-tree/{nodeId}：删除当前租户的指定菜单节点。
        group.MapDelete("/menu-tree/{nodeId}",(HttpContext h,string tenant,string nodeId,int? expectedVersion)
            =>WithWrite(h,tenant,(c,tx,a)=>a.Can("menus",true)?Delete(c,tx,a.Tenant,a.User,nodeId,expectedVersion):Results.StatusCode(403),db,lockScope:"menus"))
            .WithMetadata(ConfigurationSpecs.DeleteMenuNode, new PermissionResourceMetadata("menus","tenant-permission","menus:write"));
        var platform=app.MapGroup("/api/platform/menu-tree").RequireAuthorization();
        platform.MapGet("",(HttpContext h,bool? manage)=>{
            using var c=db.Open();
            var admin=PlatformGate(c,null,h);
            if(manage==true && admin is not null)return admin;
            var nodes=MenuRepository.Stored(c,null,MenuRepository.Platform);
            var docs=app.Environment.IsDevelopment()&&app.Configuration.RequireValue<bool>("Docs:Enabled");
            bool CanRead(string? route)=>route is not null&&PublishedPages.CanOpenPlatform(route,admin is null,docs);
            bool Allowed(Node n)=>CanRead(n.RouteKey)&&(n.Permission is null||admin is null);
            return Results.Ok(new {
                items=manage==true?nodes:VisibleTree(nodes,Allowed),
                accessibleItems=VisibleTree(nodes,Allowed,false),
                routes=PublishedPages.Platform.Values.Where(v=>manage==true||CanRead(v.Key)).Select(PageChoice),legacyOperationIds=Array.Empty<string>(),
                roles=Array.Empty<KeyLabel>(),operationIds=Array.Empty<string>(),manifestVersion=PublishedPages.Version,
                permissions=manage==true?new[]{"@platform-admin"}:Array.Empty<string>()
            });
        }).WithMetadata(ConfigurationSpecs.GetPlatformMenuTree,new PermissionResourceMetadata("platform","manual-or-dynamic"));
        platform.MapPut("/{nodeId}",(HttpContext h,string nodeId,ConfigurationSpecs.MenuNodeInput data)=>PlatformWrite(h,nodeId,data))
            .WithMetadata(ConfigurationSpecs.SavePlatformMenuNode,new PermissionResourceMetadata("platform","platform-admin","@platform-admin"));
        platform.MapDelete("/{nodeId}",(HttpContext h,string nodeId,int? expectedVersion)=>PlatformWrite(h,nodeId,null,expectedVersion))
            .WithMetadata(ConfigurationSpecs.DeletePlatformMenuNode,new PermissionResourceMetadata("platform","platform-admin","@platform-admin"));

        var draft=app.MapGroup("/api/platform/tenant-menu-template").RequireAuthorization();
        var draftGate=new PermissionResourceMetadata("platform","platform-admin","@platform-admin");
        draft.MapGet("",(HttpContext h)=>
            WithPlatform(h,(c,_,_)=>Results.Ok(new {items=MenuRepository.Stored(c,null,MenuTemplates.Draft),accessibleItems=Array.Empty<Node>(),
                routes=PublishedPages.Tenant.Values.Select(PageChoice),permissions=Permissions(),legacyOperationIds=Array.Empty<string>(),
                roles=Array.Empty<KeyLabel>(),operationIds=Array.Empty<string>(),manifestVersion=PublishedPages.Version}),db))
            .WithMetadata(draftGate,ConfigurationSpecs.GetMenuTree with {Id="getTenantMenuTemplate"});
        draft.MapPut("/{nodeId}",(HttpContext h,string nodeId,ConfigurationSpecs.MenuNodeInput data)=>PlatformWrite(h,nodeId,data,null,MenuTemplates.Draft))
            .WithMetadata(draftGate,ConfigurationSpecs.SaveMenuNode with {Id="saveTenantMenuTemplateNode"});
        draft.MapDelete("/{nodeId}",(HttpContext h,string nodeId,int? expectedVersion)=>PlatformWrite(h,nodeId,null,expectedVersion,MenuTemplates.Draft))
            .WithMetadata(draftGate,ConfigurationSpecs.DeleteMenuNode with {Id="deleteTenantMenuTemplateNode"});

        IResult PlatformWrite(HttpContext h,string nodeId,ConfigurationSpecs.MenuNodeInput? data,int? expectedVersion=null,string scope=MenuRepository.Platform)
            =>WithPlatformWrite(h,(c,tx,uid)=>data is not null?Upsert(c,tx,scope,uid,nodeId,data):Delete(c,tx,scope,uid,nodeId,expectedVersion),db,lockKey:SharedLocks.MenuPublication);
    }

    static string? Clean(string? value)=>string.IsNullOrWhiteSpace(value)?null:value.Trim();
    /// <summary>汇总菜单路由和显示名，供工作区导航使用。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tenant">需要合并内置路由与自定义菜单的租户标识。</param>
    /// <returns>路由键到本租户显示名的映射。</returns>
    internal static IReadOnlyDictionary<string,string> RouteLabels(DbConnection c,string tenant)
        =>MenuRepository.Stored(c,null,tenant).Where(n=>n.Kind=="menu"&&n.RouteKey is not null)
            .GroupBy(n=>n.RouteKey!,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>{
                var n=g.First();
                var lang=System.Globalization.CultureInfo.CurrentUICulture.Name;
                return n.Labels is not null && n.Labels.TryGetValue(lang, out var localized) ? localized : n.Label;
            },StringComparer.Ordinal);
    /// <summary>检查路由所属模块是否支持写操作。</summary>
    /// <param name="module">所属资源模块的标识。</param>
    /// <returns>模块属于可变资源或支持写入的 positions、menus、notify 模块时为 true。</returns>
    static bool CanWriteModule(string module)=>module is "positions" or "menus" or "notify"||Mutable.Contains(module);
    /// <summary>为可用路由生成读权限和适用的写权限标识。</summary>
    /// <returns>可分配的读写权限标识集合。</returns>
    static string[] Permissions()=>Labels.Keys.SelectMany(route=>CanWriteModule(route)
        ? new[]{route+":read",route+":write"}:new[]{route+":read"}).ToArray();
    /// <summary>验证操作权限与路由匹配，并检查模块是否支持写入。</summary>
    /// <param name="route">菜单关联的路由键。</param>
    /// <param name="permission">访问菜单或资源所需的操作权限。</param>
    /// <returns>权限为对应路由的 read，或为支持写入路由的 write 时为 true。</returns>
    static bool ValidPermission(string route,string permission)
        =>permission==route+":read"||(CanWriteModule(route)&&permission==route+":write");
    static bool AllowedPermission(string scope,string route,string permission)=>scope==MenuRepository.Platform
        ? permission=="@platform-admin" : Labels.ContainsKey(route)&&ValidPermission(route,permission);
    static ConfigurationSpecs.MenuPageChoice PageChoice(PublishedPage page)
    {
        var grantable=CanDelegateMenuPage(page.Scope,page.Policy);
        return new(page.Key,page.Label,page.Actions.Select(action=>new ConfigurationSpecs.MenuActionChoice(action.Key,
            action.Label,action.OperationIds,grantable&&action.OperationIds.All(TenantOperationsRegistry.Rules.ContainsKey))).ToArray(),grantable);
    }
    static bool CanOpen(Access a,string key)=>PublishedPages.CanOpenTenant(a,key);
    static bool Permitted(Access a,Node n)
        =>n.RouteKey is not null&&PublishedPages.Tenant.ContainsKey(n.RouteKey)&&
            (a.Package is null||a.Package.AllowsNode(n.Id,n.Kind,n.RouteKey,n.Permission))&&
            (a.NodeIds.Contains(n.Id)||CanOpen(a,n.RouteKey)&&(n.Permission is null||
                n.Kind=="button"&&PublishedPages.Tenant[n.RouteKey].Actions.Any(action=>action.Key==n.Permission&&
                    (a.Owner||action.OperationIds.All(TenantOperationsRegistry.MemberOperations.Contains)))||
                ValidPermission(n.RouteKey,n.Permission)&&a.Can(n.RouteKey,n.Permission.EndsWith(":write",StringComparison.Ordinal))));

    /// <summary>根据成员权限构造可见菜单树，保留可访问条目的目录结构。</summary>
    /// <param name="allowed">节点的访问权限判定。</param>
    /// <param name="all">用于建立父子关系的完整节点集合。</param>
    /// <returns>通过可见性和权限检查的菜单叶子及其有效祖先节点。</returns>
    static Node[] VisibleTree(Node[] all,Func<Node,bool> allowed,bool visibleOnly=true)
    {
        var lookup=all.ToDictionary(n=>n.Id,StringComparer.Ordinal);
        var keep=new HashSet<string>(StringComparer.Ordinal);
        foreach(var leaf in all.Where(n=>n.Kind=="menu"&&n.Enabled&&(!visibleOnly||n.Visible)&&allowed(n)))
        {
            var ancestors=new List<string>();
            var visited=new HashSet<string>(StringComparer.Ordinal){leaf.Id};
            bool valid=true;
            for(var id=leaf.ParentId;id is not null;)
            {
                if(!visited.Add(id)||!lookup.TryGetValue(id,out var parent)||!parent.Enabled||visibleOnly&&!parent.Visible||parent.Kind!="directory")
                {valid=false;break;}
                ancestors.Add(id);
                id=parent.ParentId;
            }
            if(!valid)continue;
            keep.Add(leaf.Id);
            keep.UnionWith(ancestors);
        }
        foreach(var button in all.Where(n=>n.Kind=="button"&&n.Enabled&&(!visibleOnly||n.Visible)&&n.ParentId is not null&&keep.Contains(n.ParentId)&&allowed(n)))
            keep.Add(button.Id);
        return all.Where(n=>keep.Contains(n.Id)).ToArray();
    }
    /// <summary>提取当前成员可见菜单对应的路由键。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <returns>当前成员可显示的路由键集合。</returns>
    public static HashSet<string> VisibleRouteKeys(DbConnection c,DbTransaction? tx,Access a)
        =>VisibleTree(MenuRepository.Stored(c,tx,a.Tenant),n=>Permitted(a,n))
            .Where(n=>n.Kind=="menu"&&n.RouteKey is not null).Select(n=>n.RouteKey!).ToHashSet(StringComparer.Ordinal);
    /// <summary>校验菜单写权限及树结构后保存节点，避免移动子树超过深度限制。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">当前菜单树的范围。</param>
    /// <param name="actor">已授权的操作账号。</param>
    /// <param name="requestedId">请求中指定的菜单节点标识。</param>
    /// <param name="raw">本次操作需要解析的原始字段。</param>
    /// <returns>保存成功返回节点；权限、节点字段或树结构不满足约束时返回相应错误。</returns>
    internal static IResult Upsert(DbConnection c,DbTransaction tx,string tenant,string actor,string requestedId,ConfigurationSpecs.MenuNodeInput raw)
    {
        Lock(c,tx,SharedLocks.MenuPublication);
        var current=MenuRepository.Stored(c,tx,tenant);
        var lookup=current.ToDictionary(n=>n.Id,StringComparer.Ordinal);
        var kind=Clean(raw.Kind);
        var label=Clean(raw.Label);
        var parentId=Clean(raw.ParentId);
        var route=Clean(raw.ComponentKey)??Clean(raw.RouteKey);
        var permission=Clean(raw.ActionKey)??Clean(raw.Permission);
        var local=tenant is not (MenuRepository.Platform or MenuTemplates.Draft);
        var hasRoleIds=raw.RoleIds is not null;
        var roleIds=raw.RoleIds;
        if(hasRoleIds&&(!local||roleIds is null||kind=="directory"))return Bad("请选择当前租户内的可授予角色。","configuration.menu_invalid_roles");
        var owner=local&&IsTenantOwner(c,tx,tenant,actor);
        if(hasRoleIds&&!owner)return Results.StatusCode(403);
        if(kind is not ("directory" or "menu" or "button")||label is not {Length:>0 and <=60})
            return Bad("请选择目录、菜单或按钮，标题长度为 1–60 字符。","configuration.menu_invalid_node_title");

        Node? prior=null;
        if(requestedId!="new")
        {
            if(!ConsoleKit.Infrastructure.Foundation.SnowflakeId.IsEntityId(requestedId)||!lookup.TryGetValue(requestedId,out prior))return Results.NotFound();
            if(raw.ExpectedVersion.HasValue&&raw.ExpectedVersion.Value!=prior.Version)
                return ApiContract.Error(409,"节点已变更，请刷新后重新编辑。","configuration.menu_node_conflict");
        }
        var enabled=raw.Enabled??prior?.Enabled??true;
        var path=raw.RoutePath is not null?Clean(raw.RoutePath):prior?.RoutePath??(kind=="menu"?route:null);
        if(prior?.Kind=="menu" && prior.RouteKey is ("menus" or "platform-menus") && route!=prior.RouteKey)return Bad("管理入口不能更换页面。","configuration.menu_admin_page_locked");
        if(prior is not null&&prior.Kind!=kind)return Bad("不能改变已存在的节点类型。","configuration.menu_kind_immutable");
        if(prior is null&&current.Length>=550)return Bad("菜单树最多支持 550 个节点。","configuration.menu_max_nodes");
        var id=prior?.Id??Key();
        Node? parent=null;
        if(parentId is not null&&!lookup.TryGetValue(parentId,out parent))
            return Bad("父节点必须属于当前菜单树。","configuration.menu_parent_not_found");
        if(kind=="directory")
        {
            if(path is not null||route is not null||permission is not null||parent is not null&&parent.Kind!="directory")
                return Bad("目录不绑定路由或权限，只能放在根节点或目录下。","configuration.menu_directory_parent_invalid");
        }
        else if(kind=="menu")
        {
            if(parent is not null&&parent.Kind!="directory")return Bad("菜单只能放在根节点或目录下。","configuration.menu_parent_must_be_directory");
            if(route is null||!(tenant==MenuRepository.Platform?PublishedPages.Platform:PublishedPages.Tenant).ContainsKey(route))return Bad("路由必须选择已注册的模块。","configuration.menu_route_not_registered");
            if(path is not { Length: >0 and <=200 }||path.Split('/').Any(s=>s.Length==0||
                !s.All(ch=>char.IsAsciiLetterLower(ch)||char.IsAsciiDigit(ch)||ch is '-' or '_')))
                return Bad("路径须为 1–200 个字符，各段可用小写字母、数字、短横线或下划线，以 / 分隔。","configuration.menu_invalid_path");
            if((path is "menus" or "platform-menus" or "tenant-picker"||route is "menus" or "platform-menus" or "tenant-picker")&&path!=route)
                return Bad("系统管理与租户选择入口须使用原路径。","configuration.menu_system_path_locked");
            if(route is ("menus" or "platform-menus")&&(parent is not null||permission is not null||!enabled))
                return Bad("菜单管理入口必须保留在根节点，不允许设置额外权限。","configuration.menu_root_required");
            if(permission is not null&&!AllowedPermission(tenant,route,permission))return Bad("权限码必须属于该菜单对应的模块。","configuration.menu_invalid_permission");
            if(current.Any(n=>n.Kind=="menu"&&n.RoutePath==path&&n.Id!=id))
                return ApiContract.Error(409,"该路径已被其他菜单使用。","configuration.menu_path_in_use");
            if(prior is not null&&prior.RouteKey!=route&&current.Any(n=>n.ParentId==id))
                return ApiContract.Error(409,"该菜单下已有按钮，请先移除按钮再切换模块。","configuration.menu_remove_buttons_first");
        }
        else
        {
            if(path is not null)return Bad("按钮不能配置路由路径。","configuration.menu_button_no_path");
            if(parent is not {Kind:"menu",RouteKey:not null})
                return Bad("按钮必须挂在一个菜单节点下。","configuration.menu_button_parent_required");
            if(route is not null&&route!=parent.RouteKey||permission is null||
                !AllowedPermission(tenant,parent.RouteKey,permission)&&PublishedPages.Get(tenant,parent.RouteKey)?.Actions.Any(a=>a.Key==permission)!=true)
                return Bad("按钮必须使用父菜单对应的模块及权限码。","configuration.menu_button_parent_mismatch");
            route=parent.RouteKey;
        }
        var visited=new HashSet<string>(StringComparer.Ordinal){id};
        var depth=0;
        for(var p=parent;p is not null;p=p.ParentId is not null?lookup.GetValueOrDefault(p.ParentId):null)
        {
            if(!visited.Add(p.Id))return Bad("菜单树不能形成循环。","configuration.menu_cycle_detected");
            if(++depth>20)return Bad("菜单树最多支持 20 层父节点。","configuration.menu_max_depth");
        }
        if(prior is not null && prior.ParentId!=parentId){
            var children=current.ToLookup(n=>n.ParentId);
            var level=children[id].ToArray();
            while(level.Length>0){
                if(++depth>20)return Bad("移动后子菜单超过 20 层父节点。","configuration.menu_children_max_depth");
                level=level.SelectMany(n=>children[n.Id]).ToArray();
            }
        }
        var pkg=local?ResolvePackageAccess(c,tx,tenant):null;
        if(pkg is not null)
        {
            if(prior is not null&&!pkg.AllowsNode(prior.Id,prior.Kind,prior.RouteKey,prior.Permission))
                return ApiContract.Error(403,"当前租户套餐未包含该菜单或操作权限。","configuration.menu_plan_missing_node");
            if(kind=="menu"&&!pkg.AllowsPage(route!))
                return ApiContract.Error(403,"当前租户套餐未包含该页面权限。","configuration.menu_plan_missing_page");
            if(kind=="button"&&(!pkg.AllowsPage(parent!.RouteKey!)||!pkg.AllowsAction(parent.RouteKey!,permission!)))
                return ApiContract.Error(403,"当前租户套餐未包含该操作权限。","configuration.menu_plan_missing_action");
        }
        var order=Math.Clamp(raw.Order??100,0,10000);
        var visible=route is ("menus" or "platform-menus")&&kind=="menu"||(raw.Visible??true);
        var icon=Clean(raw.Icon);
        if(icon is not (null or "folder" or "settings" or "users" or "shield" or "file" or "activity" or "home" or "bell"))return Bad("请选择有效图标。","configuration.menu_invalid_icon");
        Dictionary<string,string>? labels=null;
        if(raw.Labels is {Count:>0})
        {
            var cleaned=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var (localeKey,localeValue) in raw.Labels)
            {
                var k=Clean(localeKey);
                var v=Clean(localeValue);
                if(v is null)continue;
                if(k is null||!SharedResource.IsSupported(k)||v.Length>60)
                    return Bad("语言译文仅支持已启用语言，且每项不超过 60 字符。","configuration.menu_invalid_labels");
                cleaned[k]=v;
            }
            if(cleaned.Count>0)labels=cleaned;
        }
        var labelKey=prior?.Label==label && prior.RouteKey==route
            ? prior.LabelKey
            : prior is null && kind=="button" && route is not null && permission is not null &&
              PublishedPages.Get(tenant,route)?.Actions.FirstOrDefault(x=>x.Key==permission)?.Label==label
                ? $"pageAction.{route}.{permission}"
                : null;
        if(local&&!owner&&prior is not null&&(prior.RouteKey!=route||prior.Permission!=permission||prior.ParentId!=parentId||!prior.Enabled&&enabled))
        {
            var assigned=RoleAssignments(c,tx,tenant);
            foreach(var n in current.Where(n=>assigned.Contains(n.Id)))
                for(Node? cursor=n;cursor is not null;cursor=cursor.ParentId is null?null:lookup.GetValueOrDefault(cursor.ParentId))
                    if(cursor.Id==id)return Results.StatusCode(403);
        }
        var labelsJson=labels is null?null:JsonSerializer.Serialize(labels);
        var row=new MenuNodeRow{t=tenant,id=id,kind=kind,label=label,label_key=labelKey,labels_json=labelsJson,icon=icon,parent_id=parentId,route_key=kind=="menu"?path:route,permission=permission,sort_order=order,visible=visible?1:0};
        MenuRepository.Save(c,tx,row,prior is null);
        var version=(prior?.Version??0)+1;
        MenuRepository.SaveSettings(c,tx,new(){t=tenant,id=id,component_key=route,enabled=enabled?1:0,version=version});
        var saved=new Node(id,kind,label,parentId,route,permission,order,visible,icon,labelKey,path,enabled,version,labels);
        var definitionChanged=prior is null||(prior with {Version=version,Labels=null})!=(saved with {Labels=null})||!Node.LabelsEqual(prior.Labels,saved.Labels);
        if(roleIds is not null&&prior is not null)prior=prior with {RoleIds=RoleIds(c,tx,tenant,id)};
        if(roleIds is not null&&ReplaceNodeRoles(c,tx,tenant,id,roleIds,actor) is {} denied)return denied;
        if(raw.NewActions is { } additions)
        {
            if(kind!="menu")return Bad("只有菜单可以添加按钮列表。","configuration.menu_only_menu_accepts_buttons");
            var page=PublishedPages.Get(tenant,route!)!;
            if(additions.Length>page.Actions.Length)return Bad("按钮数量超过当前页面的可用动作。","configuration.menu_too_many_buttons");
            var used=current.Where(n=>n.Kind=="button"&&n.ParentId==id).Select(n=>n.Permission).ToHashSet();
            foreach(var addition in additions)
            {
                var action=page.Actions.SingleOrDefault(a=>a.Key==Clean(addition.Key));
                if(action is null||!used.Add(action.Key))return Bad("按钮动作不存在或已添加。","configuration.menu_button_action_invalid");
                var child=new ConfigurationSpecs.MenuNodeInput("button",action.Label,id,Order:Array.IndexOf(page.Actions,action),
                    ActionKey:action.Key,RoleIds:addition.RoleIds);
                var result=Upsert(c,tx,tenant,actor,"new",child);
                if(result is not IStatusCodeHttpResult {StatusCode:200})return result;
            }
        }
        if(local&&(roleIds is not null||raw.NewActions is not null))
            saved=MenuRepository.Stored(c,tx,tenant).Single(n=>n.Id==id) with {RoleIds=owner?RoleIds(c,tx,tenant,id):null};
        if(definitionChanged)MenuTemplates.Changed(c,tx,tenant,id,false);
        AuditContract.Track(c,tx,local?tenant:null,actor,prior is null?"menu_tree.create":"menu_tree.update",id,prior,saved);
        return Results.Ok(saved);
    }

    /// <summary>检查菜单写权限和节点约束后删除记录。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">当前菜单树的范围。</param>
    /// <param name="actor">已授权的操作账号。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>删除成功返回 204，不存在返回 404，仍有子节点返回 409。</returns>
    internal static IResult Delete(DbConnection c,DbTransaction tx,string tenant,string actor,string id,int? expectedVersion=null)
    {
        if(!ConsoleKit.Infrastructure.Foundation.SnowflakeId.IsEntityId(id))return Results.NotFound();
        Lock(c,tx,SharedLocks.MenuPublication);
        var all=MenuRepository.Stored(c,tx,tenant);
        var node=all.SingleOrDefault(n=>n.Id==id);
        if(node is null)return Results.NotFound();
        if(expectedVersion.HasValue&&expectedVersion!=node.Version)return ApiContract.Error(409,"节点已变更，请刷新后再删除。","configuration.menu_node_conflict");
        if(node.Kind=="menu" && node.RouteKey is ("menus" or "platform-menus"))return Bad("请保留菜单管理入口。","configuration.menu_admin_node_protected");
        if(all.Any(n=>n.ParentId==id))return ApiContract.Error(409,"该节点还有子节点，请先移动或删除子节点。","configuration.menu_node_has_children");
        var local=tenant is not (MenuRepository.Platform or MenuTemplates.Draft);
        if(local)
        {
            var roles=RoleIds(c,tx,tenant,id);
            if(roles.Length>0&&ReplaceNodeRoles(c,tx,tenant,id,[],actor) is {} denied)return denied;
        }
        MenuRepository.Delete(c,tx,tenant,id);
        MenuTemplates.Changed(c,tx,tenant,id,true);
        AuditContract.Track(c,tx,local?tenant:null,actor,"menu_tree.delete",id,node,null);
        return Results.NoContent();
    }
}
