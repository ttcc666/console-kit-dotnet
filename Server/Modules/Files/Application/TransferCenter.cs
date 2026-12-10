using System.Data.Common;
using System.Globalization;
using System.IO.Compression;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using Magicodes.IE.IO;
using Microsoft.VisualBasic.FileIO;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Files;

// 将上传内容预检为持久化批次，提交时重新核对数据是否已变化。
static partial class TransferCenter {
    /// <summary>保留上传文件的原始行号与各单元格，标记旧 CSV 单引号歧义。</summary>
    /// <param name="Line">源表格的行号，用于向上传者定位错误。</param>
    /// <param name="Cells">按列顺序读取的单元格文本。</param>
    /// <param name="AmbiguousQuote">是否需要操作者确认旧格式前导单引号的含义；省略时为 false。</param>
    sealed record SourceRow(int Line,string[] Cells,bool AmbiguousQuote=false);
    /// <summary>将预检错误关联到源文件中的具体行。</summary>
    /// <param name="Row">当前正在处理的持久化记录。</param>
    /// <param name="Error">返回给调用方的错误说明。</param>
    sealed record RowError(int Row,string Error);
    /// <summary>保存规范化的行和基线指纹，供提交时识别冲突。</summary>
    /// <param name="Line">源表格的行号，用于向上传者定位错误。</param>
    /// <param name="Key">当前资源的业务键，按该键精确匹配。</param>
    /// <param name="Cells">按列顺序读取的单元格文本。</param>
    /// <param name="Baseline">预检时计算的内容指纹，用于识别数据是否已变更。</param>
    sealed record NormalRow(int Line,string Key,string[] Cells,string? Baseline);
    static readonly Resource[] Providers=[new DictionaryResource(),new LocalizationResource()];
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    static readonly long RetentionSeconds=30L*86400;
    static readonly long PreviewLifetime=86400;
    /// <summary>按名称查找受支持的传输资源。</summary>
    /// <param name="name">供存储或展示的名称。</param>
    /// <returns>资源定义；未知名称返回 null。</returns>
    static Resource? Provider(string name)=>Providers.FirstOrDefault(p=>p.Key==name);
    /// <summary>用固定区域性将数值 ID 转为接口传输文本。</summary>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>十进制 ID 字符串。</returns>
    static string Id(long id)=>id.ToString(CultureInfo.InvariantCulture);
    /// <summary>从已认证请求提取账号标识。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <returns>NameIdentifier 声明值；缺失时为空字符串。</returns>
    static string User(HttpContext h)=>h.User.FindFirstValue(ClaimTypes.NameIdentifier)??"";
    /// <summary>读取启动时已校验的单批行数上限。</summary>
    /// <param name="s">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <returns>单次导入允许的数据行数，范围为 1 至 1000。</returns>
    static int MaxRows(Store s)=>s.Settings.RequireValue<int>("Files:ImportMaxRows");
    /// <summary>读取导入文件字节上限，并限制在 1 字节至 4 MiB。</summary>
    /// <param name="s">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <returns>一次上传允许的字节数，范围为 1 至 4194304。</returns>
    static int MaxFile(Store s)=>Math.Clamp(s.Settings.RequireValue<int>("Files:ImportMaxBytes"),1,4*1024*1024);
    /// <summary>构造操作权限不足响应。</summary>
    /// <returns>HTTP 403。</returns>
    static IResult Deny()=>Results.StatusCode(403);
    /// <summary>构造携带调用方错误说明的无效请求响应。</summary>
    /// <param name="message">返回给调用方的错误说明。</param>
    /// <returns>HTTP 400 错误结果。</returns>
    static IResult Bad(string message)=>ApiContract.Error(400,message);
    /// <summary>构造导入冲突响应。</summary>
    /// <param name="message">返回给调用方的错误说明。</param>
    /// <returns>携带业务原因的 HTTP 409。</returns>
    static IResult Conflict(string message)=>ApiContract.Error(409,message);
    const string CsvHeaderPrefix="ConsoleKit CSV v2: ";



    /// <summary>读取上传工作表、逐行校验并持久化预检批次；提交是独立步骤，预检不会覆盖现有业务记录。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="provider">在当前上下文中选择数据或存储后端的名称。</param>
    /// <param name="replace">是否允许导入项替换已有的同键值。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <returns>新建或复用的预检批次，包含行数、错误数及可用于后续提交的批次标识。</returns>
    static async Task<IResult> Preview(HttpContext h,string tenant,string provider,bool replace,Store store,SnowflakeId ids) {
        var p=Provider(provider);if(p is null)return Results.NotFound();
        using(var c=store.Open()) {
            var access=Gate(c,null,tenant,User(h),h);if(access is null)return Results.NotFound();
            if(!access.Can(p.Permission,true))return Deny();
        }
        var max=MaxRows(store);var fileLimit=MaxFile(store);
        var form=await UploadForm.Read(h,fileLimit,h.RequestAborted);
        if(form is null)return UploadForm.Invalid(fileLimit);
        var file=form.Files[0];
        var filename=CleanName(file.FileName);
        string ext=Path.GetExtension(filename).ToLowerInvariant();
        if(ext is not (".csv" or ".xlsx"))return Bad("只接受 CSV 或 XLSX 文件。");
        string sourceHash;
        await using(var source=file.OpenReadStream())
            sourceHash=Convert.ToHexString(await SHA256.HashDataAsync(source,h.RequestAborted));
        var rows=new List<SourceRow>();
        var errors=new List<RowError>();
        try{
            await using var stream=file.OpenReadStream();
            rows=(ext==".csv"?ReadCsv(stream,p.Columns):ReadXlsx(stream,p,max)).Take(max+1).ToList();
            // 旧 CSV 的前导单引号可能是原文，也可能来自公式转义；存在歧义时让操作者确认。
            if(form["literalQuotes"]!="on")
                foreach(var row in rows.Where(row=>row.AmbiguousQuote))
                    errors.Add(new(row.Line,"旧版或外部 CSV 含义不明确的前导单引号。请勾选保留原始单引号并重新预检，或从源系统重新导出。"));
        }catch(Exception e)when(e is not (OperationCanceledException or OutOfMemoryException or StackOverflowException)){
            h.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ConsoleKit.TransferCenter")
                .LogWarning("Transfer preflight rejected an invalid workbook ({FailureType})",e.GetType().Name);
            errors.Add(new(1,"无法读取文件，请检查表头、编码和格式。XLSX 不得含公式、宏或外部关系。"));
        }
        if(errors.Count==0&&(rows.Count==0||rows.Count>max))errors.Add(new(0,$"数据应包含 1–{max} 行。"));
        return EndpointTransactions.With(h,tenant,(c,tx,a)=> {
            if(!a.Can(p.Permission,true))return Deny();
            var normalized=new List<NormalRow>();
            var duplicates=new HashSet<string>(StringComparer.Ordinal);
            if(errors.Count==0)foreach(var source in rows){
                NormalRow? record=null;
                var error=source.Cells.Length==p.Columns.Length?p.Normalize(source,out record):"列数与表头不符。";
                if(error is null&&!duplicates.Add(record!.Key))error="文件中存在相同的键。";
                if(error is null)normalized.Add(record!);else errors.Add(new(source.Line,error));
            }
            var existing=p.Current(c,tx,tenant,normalized.Select(x=>x.Key));
            var create=0;var update=0;
            for(int i=0;i<normalized.Count;i++){
                var row=normalized[i];
                if(existing.TryGetValue(row.Key,out var previous)){
                    update++;
                    if(!replace)errors.Add(new(row.Line,"数据已经存在。如需覆盖请明确启用覆盖并重新预检。"));
                    normalized[i]=row with{Baseline=previous.fingerprint};
                }else create++;
            }
            if(p.CapacityError(c,tx,tenant,create) is {} capacityError)errors.Add(new(0,capacityError));
            var now=Now();
            var payload=JsonSerializer.Serialize(normalized,Json);
            if(Encoding.UTF8.GetByteCount(payload)>1024*1024)errors.Add(new(0,"标准化后的批次超过 1 MiB，请拆分文件。"));
            var failureJson=JsonSerializer.Serialize(errors.OrderBy(x=>x.Row),Json);
            var fingerprint=Digest(p.Key+"\n"+replace+"\n"+filename+"\n"+sourceHash+"\n"+payload+"\n"+failureJson);
            var orm=Orm(c,tx);
            var expiry=now-PreviewLifetime;
            var pruneBefore=now-RetentionSeconds;
            var actor=a.User;
            var existingBatch=TransferRepository.MatchingPreview(orm,tenant,actor,p.Key,fingerprint,expiry);
            if(existingBatch is not null)return Results.Ok(Batch(existingBatch));
            var (pending,history)=TransferRepository.PruneAndCount(orm,tenant,actor,expiry,pruneBefore);
            if(pending>=20||history>=200)return ApiContract.Error(429,"当前账号的导入批次达到上限。取消待提交批次后可释放待处理空间；历史批次保留 30 天。");
            var id=ids.Next();var state=errors.Count==0?"ready":"invalid";
            var batch=new TransferBatch{id=id,tenant=tenant,actor=actor,provider=p.Key,filename=filename,status=state,
                fingerprint=fingerprint,normalized=state=="ready"?payload:"",errors=failureJson,row_count=Math.Min(rows.Count,max+1),
                create_count=create,update_count=update,created_at=now,updated_at=now};
            TransferRepository.Insert(orm,batch);
            Audit(c,tx,tenant,a.User,"transfer.preview",$"{p.Key}:{Id(id)}:{state}");
            return Results.Ok(Batch(batch));
        },store,true);
    }

    /// <summary>去除上传路径和控制字符，并保留文件名末尾最多 160 个字符。</summary>
    /// <param name="source">上传时客户端提供的名称，可含目录部分。</param>
    /// <returns>适用于展示的末段文件名。</returns>
    static string CleanName(string source) {
        var name=Path.GetFileName(source.Replace('\\','/'));
        name=new string(name.Where(x=>!char.IsControl(x)).ToArray());
        return name.Length<=160?name:name[^160..];
    }
    /// <summary>将超出预检有效期的 ready 批次映射为 expired，供响应展示。</summary>
    /// <param name="r">保存预检状态、操作者与统计信息的持久化批次。</param>
    /// <returns>用于响应的批次状态字符串。</returns>
    static string Status(TransferBatch r)=>r.status=="ready"&&r.created_at<=Now()-PreviewLifetime?"expired":r.status;
    /// <summary>从批次中还原逐行预检错误。</summary>
    /// <param name="r">保存预检状态、操作者与统计信息的持久化批次。</param>
    /// <returns>该批次记录的逐行错误。</returns>
    static RowError[] Errors(TransferBatch r)=>JsonSerializer.Deserialize<RowError[]>(r.errors,Json)??[];
    /// <summary>构造批次响应；按请求决定是否包含完整的预检详情。</summary>
    /// <param name="r">保存预检状态、操作者与统计信息的持久化批次。</param>
    /// <param name="full">是否在批次表示中包含完整详情；省略时为 true。</param>
    /// <returns>包含状态、统计和过期时间的批次表示；full 为 true 时附最多 30 条错误。</returns>
    static object Batch(TransferBatch r,bool full=true) {
        var errors=Errors(r);
        return new{id=Id(r.id),provider=r.provider,filename=r.filename,status=Status(r),rows=r.row_count,
            create=r.create_count,update=r.update_count,errorCount=errors.Length,errors=full?errors.Take(30):[],
            at=r.created_at,updatedAt=r.updated_at,expiresAt=r.created_at+PreviewLifetime};
    }
    /// <summary>将工作簿字节包装为带 .xlsx 文件名和对应媒体类型的下载响应。</summary>
    /// <param name="content">已校验的内容或准备写出的文件字节。</param>
    /// <param name="name">供存储或展示的名称。</param>
    /// <returns>带工作簿媒体类型和 .xlsx 下载文件名的附件响应。</returns>
    static IResult Spreadsheet(byte[] content,string name)=>Results.File(content,"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",name+".xlsx");
    /// <summary>判断单元格文本是否需要 CSV 公式转义。</summary>
    /// <param name="value">尚未转义的原始单元格文本。</param>
    /// <returns>去除前导空白后以公式前缀开头，或原文以制表、换行或回车开头时为 true。</returns>
    static bool NeedsCsvProtection(string value)=>
        value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@'||value.FirstOrDefault() is '\r' or '\n' or '\t';
    /// <summary>生成可下载的 CSV，转义引号与公式前缀；传输格式包含可识别的版本表头。</summary>
    /// <param name="headings">预期列标题及其排列顺序。</param>
    /// <param name="rows">按调用顺序传入的数据行。</param>
    /// <param name="transfer">为 true 时给首列表头加入传输格式标记；省略时为 true。</param>
    /// <returns>带表头的 UTF-8 CSV 内容。</returns>
    static byte[] Csv(string[] headings,IEnumerable<string[]> rows,bool transfer=true) {
        // 将一个值写为带双引号的 CSV 字段，并保护原始单引号及可能的公式前缀。
        // value：要校验或写入的字段值。
        // 返回：可直接写入 CSV 的单元格字符串。
        static string Quote(string value){
            if(value.StartsWith('\'')||NeedsCsvProtection(value))value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        var data=new StringBuilder();
        if(transfer)data.Append(CsvHeaderPrefix);
        data.AppendJoin(',',headings).Append("\r\n");
        foreach(var values in rows)data.AppendJoin(',',values.Select(Quote)).Append("\r\n");
        return [..Encoding.UTF8.GetPreamble(),..Encoding.UTF8.GetBytes(data.ToString())];
    }
    /// <summary>按已知表头读取 CSV，识别传输版本、恢复转义并标记旧格式的歧义。</summary>
    /// <param name="data">包含 CSV 文本的上传流。</param>
    /// <param name="columns">预期列标题及其排列顺序。</param>
    /// <returns>包含源行号、单元格文本和旧版转义歧义标记的数据行序列。</returns>
    static IEnumerable<SourceRow> ReadCsv(Stream data,string[] columns) {
        using var reader=new StreamReader(data,new UTF8Encoding(false,true),detectEncodingFromByteOrderMarks:false,4096,leaveOpen:true);
        using var csv=new TextFieldParser(reader){TextFieldType=FieldType.Delimited,HasFieldsEnclosedInQuotes=true,TrimWhiteSpace=false};
        csv.SetDelimiters(",");
        var header=(csv.ReadFields()??[]).Select(x=>x.TrimStart('\uFEFF').Trim()).ToArray();
        bool versioned=header.Length>0&&header[0].StartsWith(CsvHeaderPrefix,StringComparison.Ordinal);
        if(versioned)header[0]=header[0][CsvHeaderPrefix.Length..];
        if(!header.SequenceEqual(columns,StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Header does not match provider.");
        while(!csv.EndOfData){
            var i=checked((int)csv.LineNumber);
            if(csv.ReadFields() is not {} fields)continue;
            bool ambiguous=false;
            for(int j=0;j<fields.Length;j++){
                string value=fields[j];
                if(!value.StartsWith('\''))continue;
                string original=value[1..];
                if(versioned && (original.StartsWith('\'')||NeedsCsvProtection(original)))fields[j]=original;
                else if(!versioned && NeedsCsvProtection(original))ambiguous=true;
            }
            yield return new(i,fields,ambiguous);
        }
    }
    /// <summary>校验工作簿后按资源类型读取 XLSX 数据行。</summary>
    /// <param name="stream">本次读取或传输使用的流。</param>
    /// <param name="p">描述本次导入导出资源、权限与表头的定义。</param>
    /// <param name="max">调用方允许的最大处理量。</param>
    /// <returns>对应资源列顺序的数据行；首条数据位于工作表第 2 行。</returns>
    static IEnumerable<SourceRow> ReadXlsx(Stream stream,Resource p,int max) {
        ValidateWorkbook(stream,max);stream.Position=0;
        return p.ReadRows(stream);
    }
    /// <summary>核对 XLSX 表头与预期列，再按指定行模型读取数据。</summary>
    /// <typeparam name="T">工作表每行对应的模型类型。</typeparam>
    /// <param name="stream">本次读取或传输使用的流。</param>
    /// <param name="columns">预期列标题及其排列顺序。</param>
    /// <returns>按 columns 列表映射得到的 T 实例序列。</returns>
    static IEnumerable<T> ReadSheet<T>(Stream stream,string[] columns) where T:class,new() {
        string[] found;
        using(var reader=new XlsxReader(stream,true))found=reader.ReadHeader();
        if(!found.Select(x=>x.Trim()).SequenceEqual(columns,StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Header does not match provider.");
        stream.Position=0;
        var mapped=new XlsxReadOptions<T>();
        for(int i=0;i<columns.Length;i++)mapped.MapHeader(found[i],columns[i]);
        return Xlsx.Read<T>(stream,mapped,_=>throw new InvalidDataException("Invalid sheet cell."),true);
    }
    /// <summary>检查工作簿的结构及规模，拒绝不支持的公式、宏和外部关系。</summary>
    /// <param name="stream">本次读取或传输使用的流。</param>
    /// <param name="maxRows">允许读取的最多数据行数。</param>
    static void ValidateWorkbook(Stream stream,int maxRows) {
        if(!stream.CanSeek)throw new InvalidDataException("A seekable workbook is required.");
        using var zip=new ZipArchive(stream,ZipArchiveMode.Read,leaveOpen:true);
        if(zip.Entries.Count is <1 or >100||zip.GetEntry("[Content_Types].xml") is null)throw new InvalidDataException("Invalid package.");
        long budget=8L*1024*1024;var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int sheets=0;
        foreach(var entry in zip.Entries){
            var name=entry.FullName;
            if(!names.Add(name)||name.Split('/').Contains("..")||name.Contains('\\')||name.StartsWith('/')||name.Contains("vba",StringComparison.OrdinalIgnoreCase)||
                name.Contains("externalLink",StringComparison.OrdinalIgnoreCase)||name.Contains("embeddings",StringComparison.OrdinalIgnoreCase)||
                name.Contains("activeX",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unsupported package entry.");
            if(name.StartsWith("xl/worksheets/",StringComparison.OrdinalIgnoreCase)&&name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)&&++sheets>1)
                throw new InvalidDataException("Use one worksheet.");
            using var input=entry.Open();using var copy=new MemoryStream();
            var xmlPart=name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)||name.EndsWith(".rels",StringComparison.OrdinalIgnoreCase);
            byte[] buffer=new byte[32768];
            for(int length;(length=input.Read(buffer))>0;){
                budget-=length;if(budget<0)throw new InvalidDataException("Workbook content exceeds budget.");
                if(xmlPart)copy.Write(buffer,0,length);
            }
            if(copy.Length==0)continue;
            copy.Position=0;
            using var xml=XmlReader.Create(copy,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8*1024*1024});
            while(xml.Read()){
                if(xml.NodeType!=XmlNodeType.Element)continue;
                if(xml.LocalName=="f"||string.Equals(xml.GetAttribute("TargetMode"),"External",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Formulas and external relationships are blocked.");
                if(xml.LocalName=="row"&&int.TryParse(xml.GetAttribute("r"),out var row)&&row>maxRows+1)
                    throw new InvalidDataException("Worksheet row limit.");
            }
        }
    }
    /// <summary>按资源权限及操作者限定分页查询导入批次历史。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>当前操作者可查看的批次摘要分页。</returns>
    internal static IResult ListBatches(Store store,DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,PageQuery query)
    {
            var allowed=Providers.Where(p=>a.Can(p.Permission)).ToArray();
            if(allowed.Length==0)return Deny();
            if(ApiContract.ValidatePage(query) is { } invalid)return invalid;
            var rows=TransferRepository.List(c,tx,tenant,a.User,allowed.Select(p=>p.Key).ToArray(),query);
            var preview=a.ForOperation("previewTransfer");
            var providers=allowed.Select(p=>new{key=p.Key,label=p.Label,columns=p.Columns,canImport=preview.Can(p.Permission,true)});
            return ApiContract.Page(rows.Select(r=>Batch(r,false)),query,new{providers,maxFileBytes=MaxFile(store),maxRows=MaxRows(store)});
    }
    /// <summary>检查资源和格式以及当前成员读权限后导出数据。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="provider">在当前上下文中选择数据或存储后端的名称。</param>
    /// <param name="format">请求导出或读取的文件格式。</param>
    /// <returns>CSV 或 XLSX 附件；资源或格式未知返回 404，缺少读取权限返回 403。</returns>
    internal static IResult ExportBatch(Store store,DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string provider,string format)
    {
            var p=Provider(provider);if(p is null||format is not ("csv" or "xlsx"))return Results.NotFound();
            if(!a.Can(p.Permission))return Deny();
            return p.Export(c,tx,tenant,format,MaxRows(store));
    }
    /// <summary>查询属于当前操作者的预检批次详情。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>含预检错误的批次详情；批次不可见时返回 404。</returns>
    internal static IResult GetBatch(Store store,DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string id)
    {
            var row=TransferRepository.Find(c,tx,tenant,a.User,id);
            return row is null||!a.Can(Provider(row.provider)!.Permission)?Results.NotFound():Results.Ok(Batch(row));
    }
    /// <summary>导出指定批次的逐行预检错误 CSV。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>包含 Row 与 Error 两列的 CSV 附件；批次不可见时返回 404。</returns>
    internal static IResult GetErrors(Store store,DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string id)
    {
            var row=TransferRepository.Find(c,tx,tenant,a.User,id);
            if(row is null||!a.Can(Provider(row.provider)!.Permission))return Results.NotFound();
            return Results.File(Csv(["Row","Error"],Errors(row).Select(e=>new[]{e.Row.ToString(CultureInfo.InvariantCulture),e.Error}),transfer:false),"text/csv; charset=utf-8","transfer-errors.csv");
    }
    /// <summary>在事务中取消当前操作者可访问的待提交批次。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>已取消的批次详情；已提交的批次返回冲突响应。</returns>
    internal static IResult CancelBatch(Store store,DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string id)
    {
            var row=TransferRepository.Find(c,tx,tenant,a.User,id);if(row is null)return Results.NotFound();
            if(!a.Can(Provider(row.provider)!.Permission,true))return Deny();
            if(row.status=="committed")return Conflict("已提交的批次不能取消。");
            if(row.status!="cancelled"){
                TransferRepository.Finish(c,tx!,tenant,row,"cancelled");
                Audit(c,tx,tenant,a.User,"transfer.cancel",id);
            }
            return Results.Ok(Batch(row));
    }
    /// <summary>核对待提交状态、权限、有效期及基线指纹后，原子写入已预检数据并结束批次。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <returns>提交后的批次状态和统计；预检失效或数据已变化时返回对应错误。</returns>
    internal static IResult CommitBatch(Store store,DbConnection c,DbTransaction? tx,ConsoleKit.Tenancy.Access a,HttpContext h,string tenant,string id,SnowflakeId ids)
    {
            var row=TransferRepository.Find(c,tx,tenant,a.User,id);if(row is null)return Results.NotFound();
            var provider=Provider(row.provider)!;
            if(!a.Can(provider.Permission,true))return Deny();
            if(row.status=="committed")return Results.Ok(Batch(row));
            if(Status(row)!="ready")return Conflict("此批次不可提交，请重新预检。");
            var normalized=JsonSerializer.Deserialize<List<NormalRow>>(row.normalized,Json)??[];
            var current=provider.Current(c,tx,tenant,normalized.Select(x=>x.Key));
            var stale=normalized.Where(x=>x.Baseline!=current.GetValueOrDefault(x.Key)?.fingerprint)
                .Select(x=>new RowError(x.Line,"该数据在预检后已发生变化，请重新预检。")).ToArray();
            if(stale.Length>0)return ApiContract.Error(409,"预检后数据已变化，此批次未写入。",details:stale.Take(30));
            if(provider.CapacityError(c,tx,tenant,row.create_count) is {} capacityError)return Conflict(capacityError);
            provider.Commit(c,tx!,tenant,a.User,normalized,current,ids,h.RequestAborted);
            TransferRepository.Finish(c,tx!,tenant,row,"committed");
            Audit(c,tx,tenant,a.User,"transfer.commit",$"{provider.Key}:{id}");
            return Results.Ok(Batch(row));
    }

    /// <summary>根据预检有效期和历史保留期清理传输数据。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="now">供计算预检与历史保留截止时刻的 Unix 秒数。</param>
    /// <returns>清除内容的批次数与删除的历史条数。</returns>
    internal static (int PreviewsCleared,int HistoryDeleted) Prune(Store store,long now)
        =>TransferRepository.Prune(store,now-PreviewLifetime,now-RetentionSeconds);
}
