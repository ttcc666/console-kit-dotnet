using Microsoft.AspNetCore.Http.Features;
namespace ConsoleKit.Files;

// 从 multipart 请求读取上传文件和表单选项，统一处理无效表单。
static class UploadForm {
    /// <summary>校验请求的媒体类型、上传限额和表单结构，读取通过校验的单个上传文件。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="max">单文件内容上限，单位字节；表单另留协议开销。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>有效的单文件 multipart 表单；类型、大小或文件字段不符时为 null。</returns>
    public static async Task<IFormCollection?> Read(HttpContext h,long max,CancellationToken ct){
        if(!h.Request.HasFormContentType||
            !h.Request.ContentType!.StartsWith("multipart/form-data",StringComparison.OrdinalIgnoreCase)||
            h.Request.ContentLength>max+32768)return null;
        var limit=h.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if(limit is {IsReadOnly:false})limit.MaxRequestBodySize=max+32768;
        h.Features.Set<IFormFeature>(new FormFeature(h.Request,new FormOptions{
            MultipartBodyLengthLimit=max,ValueLengthLimit=256,ValueCountLimit=8,MultipartHeadersCountLimit=10
        }));
        try{
            var form=await h.Request.ReadFormAsync(ct);
            return form.Files.Count==1&&form.Files[0].Name=="file"&&form.Files[0].Length>0&&form.Files[0].Length<=max?form:null;
        }catch(InvalidDataException){return null;}catch(BadHttpRequestException){return null;}
    }
    /// <summary>为不符合上传要求的文件构造包含文件大小上限的错误响应。</summary>
    /// <param name="max">告知用户的单文件上限，单位字节。</param>
    /// <returns>说明上传要求及字节上限的 HTTP 400 响应。</returns>
    public static IResult Invalid(long max)=>ApiContract.Error(400,$"请选择一个文件，文件大小必须在 1 到 {max} 字节之间。","files.invalid_upload_file",args:new Dictionary<string,object?>{{"maxBytes",max}});
}
