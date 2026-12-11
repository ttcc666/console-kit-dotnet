using ConsoleKit.Tenancy;
using System.Diagnostics;
using ConsoleKit.Identity;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using static ConsoleKit.Infrastructure.Persistence.Store;
using ConsoleKit.Infrastructure.Foundation;
using Microsoft.Extensions.Localization;

namespace ConsoleKit.Files;

// 将字典报表交给 PDF 渲染器导出，并限制并发渲染任务。
/// <summary>初始化字典报表导出服务，使用配置指定渲染程序和资源上限。</summary>
/// <param name="cfg">当前应用配置，从对应模块配置节读取所需选项。</param>
/// <param name="log">记录当前模块运行与异常信息的日志服务。</param>
sealed class DictionaryPdf(IConfiguration cfg,ILogger<DictionaryPdf> log,IStringLocalizer<SharedResource> text){

    static readonly SemaphoreSlim Slots=new(2,2);
    /// <summary>校验租户读取权限并加载字典，在渲染时限及输出大小限制内生成 PDF。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <returns>PDF 附件响应；渲染器不可用或生成失败时返回 503。</returns>
    public async Task<IResult> Export(HttpContext h,string t,Store db){
        var uid=h.User.FindFirstValue(ClaimTypes.NameIdentifier)??"";
        int MaxRows=Math.Clamp(cfg.RequireValue<int>("Files:PdfMaxRows"),1,10000);
        List<DictionarySheetRow> records;string tenant;
        using(var c=db.Open()){
            var access=Gate(c,null,t,uid,h);if(access is null)return Results.NotFound();
            if(!access.Can("dictionary"))return Results.StatusCode(403);
            if(TenantName(c,t) is not { } tenantName)return Results.NotFound();
            tenant=tenantName;
            records=DictionaryTransfer.RowsToExport(c,t,MaxRows+1);
        }
        if(records.Count>MaxRows)
            return ApiContract.Error(413,text["pdf.rows_limit",MaxRows].Value,"files.pdf_rows_limit",args:new Dictionary<string,object?>{{"maxRows",MaxRows}});
        string? executable=cfg["Files:PdfExecutable"];
        if(string.IsNullOrWhiteSpace(executable)||!Path.IsPathFullyQualified(executable)||!File.Exists(executable))
            return ApiContract.Error(503,text["pdf.renderer_unconfigured"].Value,"files.pdf_renderer_unconfigured");
        var template=Render(tenant,records,text);
        if(!await Slots.WaitAsync(TimeSpan.FromSeconds(1),h.RequestAborted))
            return ApiContract.Error(429,text["pdf.renderer_busy"].Value,"files.pdf_renderer_busy");
        try{
            return Results.File(await Convert(executable,template,Math.Clamp(cfg.RequireValue<int>("Files:PdfTimeoutSeconds"),1,120),Math.Clamp(cfg.RequireValue<int>("Files:PdfMaxBytes"),1024,64*1024*1024),h.RequestAborted),"application/pdf","dictionary.pdf");
        }catch(Exception e)when(e is not OutOfMemoryException){
            log.LogWarning("PDF generation failed ({FailureType})",e.GetType().Name);
            return ApiContract.Error(503,text["pdf.renderer_unavailable"].Value,"files.pdf_renderer_unavailable");
        }finally{Slots.Release();}
    }
    /// <summary>将租户与字典行编码到报表 HTML 中，避免单元格文本被解释为标签。</summary>
    /// <param name="tenant">显示在报表中的租户文本，写入 HTML 时会编码。</param>
    /// <param name="rows">按调用顺序传入的数据行。</param>
    /// <returns>供 PDF 转换器读取的 HTML。</returns>
    static string Render(string tenant,IEnumerable<DictionarySheetRow> rows,IStringLocalizer<SharedResource> text){
        var e=HtmlEncoder.Default;
        var locale=System.Globalization.CultureInfo.CurrentUICulture.Name;
        var html=new StringBuilder($$"""
            <!doctype html><html lang="{{locale}}"><head><meta charset="utf-8"><title>{{e.Encode(text["pdf.dictionary.title"].Value)}}</title>
            <style>
            @page{size:A4;margin:18mm} body{font:11pt "Noto Sans CJK SC","Microsoft YaHei","PingFang SC",sans-serif;color:#17293c}
            table{border-collapse:collapse;width:100%;table-layout:fixed}th,td{border:1px solid #9eb4c1;padding:5pt;text-align:left;word-wrap:break-word}
            th{background:#dce8ef}tr{break-inside:avoid}h1{color:#075d70}
            </style></head><body><h1>{{e.Encode(text["pdf.dictionary.title"].Value)}}</h1><p>{{e.Encode(text["pdf.dictionary.tenant"].Value)}}
            """);
        html.Append(e.Encode(tenant)).Append("</p><table><thead><tr><th>").Append(e.Encode(text["pdf.dictionary.group"].Value))
            .Append("</th><th>").Append(e.Encode(text["pdf.dictionary.key"].Value)).Append("</th><th>")
            .Append(e.Encode(text["pdf.dictionary.label"].Value)).Append("</th><th>").Append(e.Encode(text["pdf.dictionary.active"].Value)).Append("</th></tr></thead><tbody>");
        foreach(var r in rows)
            html.Append("<tr><td>").Append(e.Encode(r.Group)).Append("</td><td>").Append(e.Encode(r.Key))
                .Append("</td><td>").Append(e.Encode(r.Label)).Append("</td><td>").Append(e.Encode(r.Active)).Append("</td></tr>");
        return html.Append("</tbody></table></body></html>").ToString();
    }
    /// <summary>启动配置的 PDF 转换程序，传入报表 HTML，按请求取消、截止时间和大小上限读取结果。</summary>
    /// <param name="program">配置指定的 PDF 转换器可执行文件。</param>
    /// <param name="html">已编码用户文本的报表 HTML。</param>
    /// <param name="timeoutSeconds">等待外部操作的最长时间，单位秒。</param>
    /// <param name="maxPdfBytes">输出或文件的字节上限。</param>
    /// <param name="request">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>转换器成功生成的 PDF 字节。</returns>
    static async Task<byte[]> Convert(string program,string html,int timeoutSeconds,int maxPdfBytes,CancellationToken request){
        // No shell, no user-provided paths or options, no arbitrary submitted HTML or external resources.
        using var p=new Process{StartInfo=new ProcessStartInfo(program){
            UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=new UTF8Encoding(false),CreateNoWindow=true
        }};
        p.StartInfo.ArgumentList.Add("--quiet");
        p.StartInfo.ArgumentList.Add("--encoding");
        p.StartInfo.ArgumentList.Add("utf-8");
        p.StartInfo.ArgumentList.Add("-");p.StartInfo.ArgumentList.Add("-");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(request);
        deadline.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var ct=deadline.Token;
        if(!p.Start())throw new IOException("Could not start renderer.");
        try{
            var read=Capture(p.StandardOutput.BaseStream,maxPdfBytes,ct);
            var stderr=p.StandardError.BaseStream.CopyToAsync(Stream.Null,ct);
            await p.StandardInput.WriteAsync(html.AsMemory(),ct);
            p.StandardInput.Close();
            await Task.WhenAll(p.WaitForExitAsync(ct),read,stderr);
            var pdf=await read;
            if(p.ExitCode!=0||pdf.Length<5||!pdf.AsSpan(0,5).SequenceEqual("%PDF-"u8))throw new InvalidDataException("Invalid renderer output.");
            return pdf;
        }catch{
            if(!p.HasExited)try{p.Kill(entireProcessTree:true);}catch(InvalidOperationException){}
            throw;
        }
    }
    /// <summary>在读取渲染器输出时累计字节数，超过上限立即中止。</summary>
    /// <param name="stream">本次读取或传输使用的流。</param>
    /// <param name="maxPdfBytes">输出或文件的字节上限。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>完整的 PDF 输出字节。</returns>
    /// <exception cref="IOException">转换器输出超过 maxPdfBytes。</exception>
    static async Task<byte[]> Capture(Stream stream,int maxPdfBytes,CancellationToken ct){
        using var bytes=new MemoryStream();
        byte[] buf=new byte[32768];int n;
        while((n=await stream.ReadAsync(buf,ct))>0){
            if(bytes.Length+n>maxPdfBytes)throw new IOException("PDF output limit exceeded.");
            bytes.Write(buf,0,n);
        }
        return bytes.ToArray();
    }
}
