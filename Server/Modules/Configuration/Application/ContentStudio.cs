using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 处理租户语言覆盖、内容模板和历史版本，预览与保存共用模板规则。
static partial class ContentStudio {
    /// <summary>携带单个租户语言覆盖项的语言、消息键和替换文本。</summary>
    /// <param name="Locale">语言代码，例如 zh-CN 或 en-US。</param>
    /// <param name="Key">当前资源的业务键，按该键精确匹配。</param>
    /// <param name="Value">要校验或写入的字段值。</param>
    record OverrideInput(string? Locale,string? Key,string? Value);
    /// <summary>携带创建或修改模板所需内容及并发检查版本。</summary>
    /// <param name="Key">当前资源的业务键，按该键精确匹配。</param>
    /// <param name="Name">供存储或展示的名称。</param>
    /// <param name="Channel">投递或模板使用的渠道标识。</param>
    /// <param name="Subject">邮件或模板的主题。</param>
    /// <param name="Body">待提交或展示的正文。</param>
    /// <param name="ExpectedVersion">调用方读到的当前版本，用于检测并发变更。</param>
    record TemplateInput(string? Key,string? Name,string? Channel,string? Subject,string? Body,int? ExpectedVersion);
    /// <summary>组合预览用的消息模板与占位符替换值。</summary>
    /// <param name="Channel">投递或模板使用的渠道标识。</param>
    /// <param name="Subject">邮件或模板的主题。</param>
    /// <param name="Body">待提交或展示的正文。</param>
    /// <param name="Values">按输入顺序传入的值。</param>
    record PreviewInput(string? Channel,string? Subject,string? Body,Dictionary<string,string?>? Values);
    /// <summary>指定要恢复的模板历史版本和调用方读到的当前版本。</summary>
    /// <param name="Version">操作依据的记录版本。</param>
    /// <param name="ExpectedVersion">调用方读到的当前版本，用于检测并发变更。</param>
    record TemplateRollbackInput(int Version,int ExpectedVersion);
    /// <summary>保存经过校验的模板渠道、主题与正文。</summary>
    /// <param name="Channel">投递或模板使用的渠道标识。</param>
    /// <param name="Subject">邮件或模板的主题。</param>
    /// <param name="Body">待提交或展示的正文。</param>
    record TextContent(string Channel,string Subject,string Body);
    /// <summary>提供校验本地化消息键的源生成正则表达式。</summary>
    /// <returns>校验本地化消息键的共享正则。</returns>
    [GeneratedRegex(@"\A[a-zA-Z][a-zA-Z0-9_.-]{0,99}\z",RegexOptions.CultureInvariant)] private static partial Regex MessageKey();
    /// <summary>提供校验模板业务键的源生成正则表达式。</summary>
    /// <returns>校验模板业务键的共享正则。</returns>
    [GeneratedRegex(@"\A[a-z][a-z0-9_.-]{0,63}\z",RegexOptions.CultureInvariant)] private static partial Regex TemplateKey();
    /// <summary>匹配模板占位符并捕获变量名称，供验证和预览共用。</summary>
    /// <returns>识别模板占位符及其键名的正则。</returns>
    [GeneratedRegex(@"\{\{\s*([a-zA-Z][a-zA-Z0-9_.-]{0,63})\s*\}\}",RegexOptions.CultureInvariant)] private static partial Regex Placeholder();
    /// <summary>判断语言标识是否被内置资源支持。</summary>
    /// <param name="locale">语言代码，例如 zh-CN 或 en-US。</param>
    /// <returns>已注册的语言返回 true。</returns>
    /// <summary>用固定区域性将数值 ID 转为接口传输文本。</summary>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>十进制 ID 字符串。</returns>
    static string Id(long id)=>id.ToString(CultureInfo.InvariantCulture);
    /// <summary>构造携带调用方错误说明的无效请求响应。</summary>
    /// <param name="error">返回给调用方的错误说明。</param>
    /// <returns>HTTP 400 错误结果。</returns>
    static IResult Bad(string error,string? code=null,IDictionary<string,object?>? args=null)=>ApiContract.Error(400,error,code,args:args);
    /// <summary>构造操作权限不足响应。</summary>
    /// <returns>HTTP 403。</returns>
    static IResult Forbidden()=>Results.StatusCode(403);
    /// <summary>为模板版本冲突构造响应，提示客户端重新加载。</summary>
    /// <returns>HTTP 412。</returns>
    static IResult Conflict()=>ApiContract.Error(412,"该模板已变更，请刷新后重试。","configuration.template_conflict");
    /// <summary>检查模板文本中的控制字符，允许回车、换行和制表符。</summary>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <returns>全部字符可接受时为 true。</returns>
    static bool SafeText(string value)=>!value.Any(ch=>char.IsControl(ch)&&ch is not ('\n' or '\r' or '\t'));
    internal const int OverrideLimit=2500;
    /// <summary>检查覆盖项的语言、键格式和文本内容。</summary>
    /// <param name="locale">语言代码，例如 zh-CN 或 en-US。</param>
    /// <param name="key">当前资源的业务键，按该键精确匹配。</param>
    /// <param name="value">保存后替换内置消息的文本。</param>
    /// <returns>错误原因；合法时返回 null。</returns>
    internal static (string Message, string Code)? ValidateOverrideFailure(string locale,string key,string value)=>!LocaleCatalog.Contains(locale)?("不支持此语言。","locale_unsupported"):
        !MessageKey().IsMatch(key)?("消息键必须以字母开头，只允许字母、数字、圆点、下划线和短横线，最多 100 字符。","configuration.override_invalid_key"):
        string.IsNullOrWhiteSpace(value)||value.Length>200||!SafeText(value)?("翻译内容必须为 1–200 个有效字符。","configuration.override_invalid_value"):null;
    internal static string? ValidateOverride(string locale,string key,string value)=>ValidateOverrideFailure(locale,key,value)?.Message;
    /// <summary>在当前租户新增或更新语言覆盖；配额只限制新增键。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="locale">语言代码，例如 zh-CN 或 en-US。</param>
    /// <param name="key">当前资源的业务键，按该键精确匹配。</param>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <returns>被写入的记录 ID；新增达到上限时为 null。</returns>
    internal static long? SaveOverride(DbConnection c,DbTransaction tx,string tenant,string locale,string key,string value,SnowflakeId ids) {
        var orm=Orm(c,tx);
        var existing=orm.Queryable<LocaleOverride>().Where(x=>x.tenant==tenant&&x.locale==locale&&x.message_key==key).First();
        if(existing is not null) {
            var id=existing.id;
            orm.Updateable<LocaleOverride>().SetColumns(x=>x.message_value==value).Where(x=>x.id==id&&x.tenant==tenant).ExecuteCommand();
            return id;
        }
        if(orm.Queryable<LocaleOverride>().Count(x=>x.tenant==tenant)>=OverrideLimit)return null;
        var next=ids.Next();
        orm.Insertable(new LocaleOverride{id=next,tenant=tenant,locale=locale,message_key=key,message_value=value}).ExecuteCommand();
        return next;
    }
    /// <summary>检查名称长度和控制字符。</summary>
    /// <param name="name">供存储或展示的名称。</param>
    /// <returns>长度在 1 至 100 且无控制字符时为 true。</returns>
    static bool ValidName(string name)=>name.Length is >=1 and <=100&&!name.Any(char.IsControl);
    /// <summary>校验渠道、主题、正文及占位符语法。</summary>
    /// <param name="channel">模板投递渠道，决定主题的校验规则。</param>
    /// <param name="subject">邮件或模板的主题。</param>
    /// <param name="body">待提交或展示的正文。</param>
    /// <returns>规范化后的模板内容；格式或长度不合法时为 null。</returns>
    static TextContent? ValidateTemplate(string? channel,string? subject,string? body) {
        subject??="";body??="";
        if(channel is not ("text" or "mail" or "sms")||subject.Length>200||subject.Any(char.IsControl)||
            string.IsNullOrWhiteSpace(body)||body.Length>4000||!SafeText(body)||(channel=="mail"&&string.IsNullOrWhiteSpace(subject)))return null;
        foreach(var part in new[]{subject,body}){
            var leftovers=Placeholder().Replace(part,"");
            if(leftovers.Contains("{{",StringComparison.Ordinal)||leftovers.Contains("}}",StringComparison.Ordinal))return null;
        }
        return new(channel,subject,body);
    }
    /// <summary>按租户与数值 ID 加载模板。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>模板行；ID 非正整数或记录不存在时返回 null。</returns>
    static ContentTemplate? Find(DbConnection c,DbTransaction? tx,string tenant,string id)=>long.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out var numeric)&&numeric>0?
        ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<ContentTemplate>().Where(x=>x.id==numeric).First():null;
    /// <summary>将模板行转换为前端展示所用的字段和字符串 ID。</summary>
    /// <param name="row">当前正在处理的持久化记录。</param>
    /// <returns>供 API 序列化的模板详情字段。</returns>
    static object TemplateRow(ContentTemplate row)=>new{
        id=Id(row.id),key=row.template_key,row.name,row.channel,row.subject,row.body,row.version,at=row.updated_at
    };
    /// <summary>更新模板当前内容、追加修订并写入操作者审计。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="user">当前账号标识。</param>
    /// <param name="row">当前正在处理的持久化记录。</param>
    /// <param name="name">供存储或展示的名称。</param>
    /// <param name="data">本次操作需要解析的原始字段。</param>
    /// <param name="action">持久化到审计或版本记录的动作标识。</param>
    /// <returns>含模板 ID 与新版本号的成功响应。</returns>
    static IResult Update(DbConnection c,DbTransaction tx,SnowflakeId ids,string tenant,string user,ContentTemplate row,string name,TextContent data,string action) {
        long id=row.id,now=Now();var version=checked(row.version+1);
        Orm(c,tx).Updateable<ContentTemplate>().SetColumns(x=>new ContentTemplate{name=name,channel=data.Channel,subject=data.Subject,body=data.Body,version=version,updated_at=now})
            .Where(x=>x.tenant==tenant&&x.id==id).ExecuteCommand();
        AddRevision(c,tx,ids,id,tenant,version,name,data,user,now);
        Audit(c,tx,tenant,user,action,Id(id));return Results.Ok(new{id=Id(id),version});
    }
    /// <summary>在当前事务中插入不可变的模板修订快照。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <param name="template">模板记录的数值 ID。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="version">操作依据的记录版本。</param>
    /// <param name="name">供存储或展示的名称。</param>
    /// <param name="content">已校验的内容或准备写出的文件字节。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    static void AddRevision(DbConnection c,DbTransaction tx,SnowflakeId ids,long template,string tenant,int version,string name,TextContent content,string actor,long now)=>
        Orm(c,tx).Insertable(new ContentTemplateRevision{id=ids.Next(),template_id=template,tenant=tenant,version=version,name=name,
            channel=content.Channel,subject=content.Subject,body=content.Body,actor=actor,updated_at=now}).ExecuteCommand();
    /// <summary>返回公共语言目录和内置文案。</summary>
    /// <param name="locale">语言代码，例如 zh-CN 或 en-US。</param>
    /// <returns>支持的语言及其消息字典，或不支持语言的错误响应。</returns>
    static IResult PublicLocale(string? locale)
    {
            var chosen=locale??LocaleCatalog.DefaultLocale;
            return LocaleCatalog.Contains(chosen)?Results.Ok(new{locale=chosen,locales=LocaleCatalog.Locales,messages=LocaleCatalog.Messages(chosen)}):Bad("不支持此语言。","locale_unsupported");
    }
    /// <summary>将租户覆盖项叠加到所选语言的内置消息上。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="locale">语言代码，例如 zh-CN 或 en-US。</param>
    /// <returns>供前端初始化翻译的完整消息集。</returns>
    static IResult TenantLocale(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string? locale)
    {
            var configured=ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<ConfigEntryRecord>()
                .Where(x=>x.name=="locale.default").Select(x=>x.value).First();
            if(configured is not null&&!LocaleCatalog.Contains(configured))throw new InvalidOperationException("Tenant default locale is not supported.");
            var chosen=locale??configured??h.Features.Get<Microsoft.AspNetCore.Localization.IRequestCultureFeature>()?.RequestCulture.UICulture.Name??LocaleCatalog.DefaultLocale;
            if(!LocaleCatalog.Contains(chosen))return Bad("不支持此语言。","locale_unsupported");
            var messages=LocaleCatalog.Messages(chosen);
            foreach(var row in ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<LocaleOverride>().Where(x=>x.locale==chosen).ToList())
                messages[row.message_key]=row.message_value;
            h.Response.Headers.ContentLanguage=chosen;
            return Results.Ok(new{locale=chosen,locales=LocaleCatalog.Locales,messages});
    }
    /// <summary>检查配置读取权限后，按语言和分页条件读取覆盖项。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="locale">语言代码，例如 zh-CN 或 en-US。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>覆盖项分页及语言列表、内置消息和当前成员的写权限。</returns>
    static IResult ListOverrides(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string? locale,PageQuery query)
    {
            if(!a.Can("config"))return Forbidden();
            var chosen=locale??LocaleCatalog.DefaultLocale;
            if(!LocaleCatalog.Contains(chosen))return Bad("不支持此语言。","locale_unsupported");
            if(ApiContract.ValidatePage(query) is { } invalid)return invalid;
            var term=query.Term;
            var rows=ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<LocaleOverride>().Where(x=>x.locale==chosen)
                .WhereIF(term.Length>0,x=>SqlFunc.CharIndexNew(x.message_key.ToLower(),term)>0||SqlFunc.CharIndexNew(x.message_value.ToLower(),term)>0)
                .OrderBy(x=>x.message_key).OrderBy(x=>x.id).ReadPage(query);
            return ApiContract.Page(rows.Select(r=>new{id=Id(r.id),locale=chosen,key=r.message_key,value=r.message_value}),
                query,new{locale=chosen,locales=LocaleCatalog.Locales,messages=LocaleCatalog.Messages(chosen),canWrite=a.ForOperation("saveLocaleOverride").Can("config",true)||a.ForOperation("deleteLocaleOverride").Can("config",true)});
    }
    /// <summary>校验配置写权限、文本和配额后保存租户覆盖项。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="body">待提交或展示的正文。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <returns>已保存的覆盖项；新增超过租户限额返回 409，请求无效返回 400。</returns>
    static IResult SetOverride(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,OverrideInput body,SnowflakeId ids)
    {
            if(!a.Can("config",true))return Forbidden();
            if(ValidateOverrideFailure(body.Locale??"",body.Key??"",body.Value??"") is {} failure)return Bad(failure.Message,failure.Code);
            var key=SaveOverride(c,tx!,tenant,body.Locale!,body.Key!,body.Value!,ids);
            if(key is null)return ApiContract.Error(409,"此租户的语言覆盖已达上限。","configuration.override_limit_reached");
            Audit(c,tx,tenant,a.User,"locale.override.save",body.Locale+"/"+body.Key);
            return Results.Ok(new{id=Id(key.Value),body.Locale,body.Key,body.Value});
    }
    /// <summary>按语言和消息键删除覆盖项，成功时写入审计。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="locale">语言代码，例如 zh-CN 或 en-US。</param>
    /// <param name="key">当前资源的业务键，按该键精确匹配。</param>
    /// <returns>成功为 204，目标不存在为 404。</returns>
    static IResult DeleteOverride(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string locale,string key)
    {
            if(!a.Can("config",true))return Forbidden();
            if(!LocaleCatalog.Contains(locale)||!MessageKey().IsMatch(key))return Bad("语言或消息键无效。","configuration.invalid_locale_or_key");
            if(Orm(c,tx).Deleteable<LocaleOverride>().Where(x=>x.tenant==tenant&&x.locale==locale&&x.message_key==key).ExecuteCommand()==0)return Results.NotFound();
            Audit(c,tx,tenant,a.User,"locale.override.delete",locale+"/"+key);return Results.NoContent();
    }
    /// <summary>搜索当前租户的模板，并按模板键分页返回。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>包含记录和当前用户写权限的分页响应。</returns>
    static IResult ListTemplates(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,PageQuery query)
    {
            if(!a.Can("config"))return Forbidden();
            if(ApiContract.ValidatePage(query) is { } invalid)return invalid;
            var term=query.Term;
            var rows=ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<ContentTemplate>()
                .WhereIF(term.Length>0,x=>SqlFunc.CharIndexNew(x.name.ToLower(),term)>0||SqlFunc.CharIndexNew(x.template_key.ToLower(),term)>0)
                .WhereIF(query.From.HasValue,x=>x.updated_at>=query.From!.Value).WhereIF(query.To.HasValue,x=>x.updated_at<=query.To!.Value)
                .OrderBy(x=>x.template_key).OrderBy(x=>x.id).ReadPage(query);
            return ApiContract.Page(rows.Select(TemplateRow),query,new{canWrite=a.ForOperation("createTemplate").Can("config",true)||a.ForOperation("updateTemplate").Can("config",true)});
    }
    /// <summary>校验模板定义及租户配额，在同一事务中保存初版、修订记录和审计。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="input">本次操作需要解析的原始字段。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <returns>创建成功返回模板 ID 和版本。</returns>
    static IResult CreateTemplate(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,TemplateInput input,SnowflakeId ids)
    {
            if(!a.Can("config",true))return Forbidden();
            var key=input.Key??"";var name=input.Name?.Trim()??"";
            var data=ValidateTemplate(input.Channel,input.Subject,input.Body);
            if(!TemplateKey().IsMatch(key)||!ValidName(name)||data is null)return Bad("模板键、显示名称、渠道或正文无效。正文可使用 {{name}} 占位符。","configuration.invalid_template_fields");
            var orm=Orm(c,tx);
            if(orm.Queryable<ContentTemplate>().Count(x=>x.tenant==tenant)>=500)
                return ApiContract.Error(409,"此租户的模板数量已达上限。","configuration.template_limit_reached");
            long id=ids.Next(),now=Now();
            orm.Insertable(new ContentTemplate{id=id,tenant=tenant,template_key=key,name=name,channel=data.Channel,subject=data.Subject,body=data.Body,version=1,updated_at=now}).ExecuteCommand();
            AddRevision(c,tx!,ids,id,tenant,1,name,data,a.User,now);
            Audit(c,tx,tenant,a.User,"template.create",Id(id));return Results.Created($"/api/t/{tenant}/templates/{Id(id)}",new{id=Id(id),version=1});
    }
    /// <summary>读取当前租户下指定模板的公开表示，缺失返回 404。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>匹配的模板详情；无读取权限返回 403，记录不存在返回 404。</returns>
    static IResult GetTemplate(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string id)
    {
            if(!a.Can("config"))return Forbidden();
            var row=Find(c,tx,tenant,id);
            return row is null?Results.NotFound():Results.Ok(TemplateRow(row));
    }
    /// <summary>根据客户端期望版本编辑模板；业务键不可更改，版本过期返回 412。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="input">本次操作需要解析的原始字段。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <returns>更新后的模板；模板不存在返回 404，期望版本过期返回 412，字段不合法返回 400。</returns>
    static IResult EditTemplate(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string id,TemplateInput input,SnowflakeId ids)
    {
            if(!a.Can("config",true))return Forbidden();
            var row=Find(c,tx,tenant,id);if(row is null)return Results.NotFound();
            if(input.ExpectedVersion!=row.version)return Conflict();
            var name=input.Name?.Trim()??"";var data=ValidateTemplate(input.Channel,input.Subject,input.Body);
            if(!ValidName(name)||data is null||(input.Key is not null&&input.Key!=row.template_key))return Bad("模板键不可修改，其他模板字段必须有效。","configuration.template_update_invalid");
            return Update(c,tx!,ids,tenant,a.User,row,name,data,"template.update");
    }
    /// <summary>按版本倒序分页列出模板修订，支持文本和时间范围过滤。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>修订列表及当前版本、写权限和是否还有下一页。</returns>
    static IResult ListVersions(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string id,PageQuery query)
    {
            if(!a.Can("config"))return Forbidden();
            var row=Find(c,tx,tenant,id);if(row is null)return Results.NotFound();
            if(ApiContract.ValidatePage(query) is { } invalid)return invalid;
            var term=query.Term;
            var revisions=ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<ContentTemplateRevision>().Where(x=>x.template_id==row.id)
                .WhereIF(term.Length>0,x=>SqlFunc.CharIndexNew(x.name.ToLower(),term)>0||SqlFunc.CharIndexNew(x.channel.ToLower(),term)>0)
                .WhereIF(query.From.HasValue,x=>x.updated_at>=query.From!.Value).WhereIF(query.To.HasValue,x=>x.updated_at<=query.To!.Value)
                .OrderByDescending(x=>x.version).ReadPage(query);
            return ApiContract.Page(revisions.Select(r=>new{
                id=Id(r.id),r.version,r.name,r.channel,r.subject,r.body,r.actor,at=r.updated_at
            }),query,new{currentVersion=row.version,canWrite=a.ForOperation("rollbackTemplate").Can("config",true)});
    }
    /// <summary>以历史快照生成新版本，保留之前的模板修订并核对期望版本。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="input">本次操作需要解析的原始字段。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <returns>按选定历史快照保存的模板；历史记录不存在返回 404，期望版本冲突返回 412。</returns>
    static IResult RollbackTemplate(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string id,TemplateRollbackInput input,SnowflakeId ids)
    {
            if(!a.Can("config",true))return Forbidden();
            var row=Find(c,tx,tenant,id);if(row is null)return Results.NotFound();
            if(input.ExpectedVersion!=row.version)return Conflict();
            if(input.Version==input.ExpectedVersion)return Bad("请选择较早版本。","configuration.template_rollback_same_version");
            var older=ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<ContentTemplateRevision>().Where(x=>x.template_id==row.id&&x.version==input.Version).First();
            return older is null?Results.NotFound():Update(c,tx!,ids,tenant,a.User,row,older.name,new(older.channel,older.subject,older.body),"template.rollback");
    }
    /// <summary>使用提供的变量预览消息主题和正文，标记缺少的变量。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="input">本次操作需要解析的原始字段。</param>
    /// <returns>渲染后的渠道、主题、正文和缺失变量名；预览过长返回 400。</returns>
    static IResult PreviewTemplate(DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,PreviewInput input)
    {
            if(!a.Can("config"))return Forbidden();
            var data=ValidateTemplate(input.Channel,input.Subject,input.Body);
            if(data is null)return Bad("模板格式无效。","configuration.template_invalid_format");
            var values=input.Values??new(StringComparer.Ordinal);
            if(values.Count>40||values.Any(x=>!MessageKey().IsMatch(x.Key)||x.Value?.Length>500||(x.Value is not null&&!SafeText(x.Value))))
                return Bad("预览最多可传入 40 个变量，每个值不超过 500 字符。","configuration.preview_too_many_variables");
            var missing=new SortedSet<string>(StringComparer.Ordinal);
            // 替换已知占位符；保留缺失的占位符并记录键名，主题中的变量换行替换为空格。
            // source：源文本、源数据或该操作的发起来源。
            // subject：是否正在渲染主题；为 true 时移除替换值中的换行。
            // 返回：渲染后的文本。
            string Render(string source,bool subject)=>Placeholder().Replace(source,m=> {
                var key=m.Groups[1].Value;
                if(!values.TryGetValue(key,out var value)||value is null){ missing.Add(key);return m.Value; }
                return subject?value.Replace('\r',' ').Replace('\n',' '):value;
            });
            var subject=Render(data.Subject,true);var body=Render(data.Body,false);
            if(subject.Length>2000||body.Length>24000)return Bad("预览结果过长，请缩短模板或变量值。","configuration.preview_output_too_long");
            return Results.Ok(new{channel=data.Channel,subject,body,missing,contentType="text/plain"});
    }
}
