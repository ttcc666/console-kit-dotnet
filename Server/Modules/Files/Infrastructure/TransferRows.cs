using System.Data.Common;
using System.Globalization;
using System.IO.Compression;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using ConsoleKit.Configuration;
using Magicodes.IE.IO;
using Microsoft.VisualBasic.FileIO;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Files;

// 保存预检内容、错误和行数统计，使提交请求可复用已确认的批次。
[SugarTable("vnext_transfer_batches")]
[SugarIndex("ix_vnext_transfer_account",nameof(tenant),OrderByType.Asc,nameof(actor),OrderByType.Asc,nameof(created_at),OrderByType.Desc)]
public sealed class TransferBatch {
    [SugarColumn(IsPrimaryKey=true)] public long id {get;set;}
    [SugarColumn(Length=64)] public string tenant {get;set;}="";
    [SugarColumn(Length=64)] public string actor {get;set;}="";
    [SugarColumn(Length=24)] public string provider {get;set;}="";
    [SugarColumn(Length=160)] public string filename {get;set;}="";
    [SugarColumn(Length=16)] public string status {get;set;}="";
    [SugarColumn(Length=64)] public string fingerprint {get;set;}="";
    [SugarColumn(ColumnDataType="text")] public string normalized {get;set;}="";
    [SugarColumn(ColumnDataType="text")] public string errors {get;set;}="";
    public int row_count {get;set;}
    public int create_count {get;set;}
    public int update_count {get;set;}
    public long created_at {get;set;}
    public long updated_at {get;set;}
}

