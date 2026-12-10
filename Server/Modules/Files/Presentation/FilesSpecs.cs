using static ConsoleKit.Infrastructure.Foundation.ApiSpec;

namespace ConsoleKit.Files;

internal static class FilesSpecs
{
    internal sealed record FileShareLink(string Url, string ProtectedUrl, long ExpiresAt);

    /// <summary>描述文件元数据及删除能力。</summary>
    internal sealed record FileItem(string Id, string Name, string Provider, long Size, long CreatedAt, bool CanDelete);

    /// <summary>描述上传成功的文件。</summary>
    internal sealed record UploadedFile(string Id, string Name, string Provider, long Size, long CreatedAt);

    /// <summary>描述可见文件、用量与配额。</summary>
    internal sealed record FileInventory(FileItem[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, string[] Providers, string DefaultProvider, long MaxFileBytes, long QuotaBytes, long UsageBytes, bool UsageIsScoped, bool Editable, bool CanUpload);

    /// <summary>描述预检行错误。</summary>
    internal sealed record TransferError(int Row, string Error);

    /// <summary>描述传输批次进度。</summary>
    internal sealed record TransferItem(string Id, string Provider, string Filename, string Status, int Rows, int Create, int Update, int ErrorCount, TransferError[] Errors, long At, long? UpdatedAt, long ExpiresAt);

    /// <summary>描述传输提供方及列定义。</summary>
    internal sealed record TransferProvider(string Key, string Label, string[] Columns, bool CanImport);

    /// <summary>描述传输批次分页。</summary>
    internal sealed record TransferPage(TransferItem[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, TransferProvider[] Providers, long MaxFileBytes, int MaxRows);

    internal static readonly Operation ListFiles = new("listFiles", "Files", Json<FileInventory>(200), null, LegalErrors);
    internal static readonly Operation UploadFile = new("uploadFile", "Files", Json<UploadedFile>(201), typeof(Multipart), LegalErrors);
    internal static readonly Operation DownloadFile = new("downloadFile", "Files", File("application/octet-stream"), null, LegalErrors);
    internal static readonly Operation CreateFileShareLink = new("createFileShareLink", "Files", Json<FileShareLink>(200), null, LegalErrors);
    internal static readonly Operation DownloadSharedFile = new("downloadSharedFile", "Files", File("application/octet-stream"), null, LegalErrors);
    internal static readonly Operation DeleteFile = new("deleteFile", "Files", Empty(204), null, LegalErrors);
    internal static readonly Operation DownloadDictionaryReport = new("downloadDictionaryReport", "Files", File("application/pdf"), null, LegalErrors);
    internal static readonly Operation ListTransfers = new("listTransfers", "Files", Json<TransferPage>(200), null, LegalErrors);
    internal static readonly Operation ExportTransfer = new("exportTransfer", "Files", File("text/csv", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), null, LegalErrors);
    internal static readonly Operation PreviewTransfer = new("previewTransfer", "Files", Json<TransferItem>(200), typeof(TransferUpload), LegalErrors);
    internal static readonly Operation GetTransferBatch = new("getTransferBatch", "Files", Json<TransferItem>(200), null, LegalErrors);
    internal static readonly Operation DownloadTransferErrors = new("downloadTransferErrors", "Files", File("text/csv"), null, LegalErrors);
    internal static readonly Operation CancelTransfer = new("cancelTransfer", "Files", Json<TransferItem>(200), null, LegalErrors);
    internal static readonly Operation CommitTransfer = new("commitTransfer", "Files", Json<TransferItem>(200), null, LegalErrors);
}
