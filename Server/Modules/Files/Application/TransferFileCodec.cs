using System.IO.Compression;
using System.Text;
using System.Xml;
using Magicodes.IE.IO;
using Microsoft.VisualBasic.FileIO;

namespace ConsoleKit.Files;

/// <summary>保留导入行号和单元格，并标记旧 CSV 的前导单引号歧义。</summary>
internal sealed record TransferSourceRow(int Line, string[] Cells, bool AmbiguousQuote = false);

internal static class TransferFileCodec
{
    private const string CsvHeaderPrefix = "ConsoleKit CSV v2: ";

    internal static bool NeedsCsvProtection(string value)
        => value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@' || value.FirstOrDefault() is '\r' or '\n' or '\t';

    internal static byte[] Csv(string[] headings, IEnumerable<string[]> rows, bool transfer = true)
    {
        static string Quote(string value)
        {
            if (value.StartsWith('\'') || NeedsCsvProtection(value)) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        var data = new StringBuilder();
        if (transfer) data.Append(CsvHeaderPrefix);
        data.AppendJoin(',', headings).Append("\r\n");
        foreach (var values in rows) data.AppendJoin(',', values.Select(Quote)).Append("\r\n");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(data.ToString())];
    }

    internal static bool MatchesHeader(string[] found, string[] columns, IEnumerable<string[]>? acceptedHeaders = null)
    {
        var normalized = found.Select(value => value.Trim()).ToArray();
        if (normalized.SequenceEqual(columns, StringComparer.OrdinalIgnoreCase))
            return true;
        return acceptedHeaders is not null && acceptedHeaders.Any(candidate => normalized.SequenceEqual(candidate, StringComparer.OrdinalIgnoreCase));
    }

    internal static IEnumerable<TransferSourceRow> ReadCsv(Stream data, string[] columns, IEnumerable<string[]>? acceptedHeaders = null)
    {
        using var reader = new StreamReader(data, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false, 4096, leaveOpen: true);
        using var csv = new TextFieldParser(reader) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        csv.SetDelimiters(",");
        var header = (csv.ReadFields() ?? []).Select(value => value.TrimStart('\uFEFF').Trim()).ToArray();
        var versioned = header.Length > 0 && header[0].StartsWith(CsvHeaderPrefix, StringComparison.Ordinal);
        if (versioned) header[0] = header[0][CsvHeaderPrefix.Length..];
        if (!MatchesHeader(header, columns, acceptedHeaders))
            throw new InvalidDataException("Header does not match provider.");
        while (!csv.EndOfData)
        {
            var line = checked((int)csv.LineNumber);
            if (csv.ReadFields() is not { } fields) continue;
            var ambiguous = false;
            for (var index = 0; index < fields.Length; index++)
            {
                var value = fields[index];
                if (!value.StartsWith('\'')) continue;
                var original = value[1..];
                if (versioned && (original.StartsWith('\'') || NeedsCsvProtection(original))) fields[index] = original;
                else if (!versioned && NeedsCsvProtection(original)) ambiguous = true;
            }
            yield return new(line, fields, ambiguous);
        }
    }

    internal static IEnumerable<T> ReadSheet<T>(Stream stream, string[] columns, IEnumerable<string[]>? acceptedHeaders = null) where T : class, new()
    {
        string[] found;
        using (var reader = new XlsxReader(stream, true)) found = reader.ReadHeader();
        if (!MatchesHeader(found, columns, acceptedHeaders))
            throw new InvalidDataException("Header does not match provider.");
        stream.Position = 0;
        var mapped = new XlsxReadOptions<T>();
        for (var index = 0; index < columns.Length; index++) mapped.MapHeader(found[index], columns[index]);
        return Xlsx.Read<T>(stream, mapped, _ => throw new InvalidDataException("Invalid sheet cell."), true);
    }

    internal static void ValidateWorkbook(Stream stream, int maxRows)
    {
        if (!stream.CanSeek) throw new InvalidDataException("A seekable workbook is required.");
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count is < 1 or > 100 || zip.GetEntry("[Content_Types].xml") is null)
            throw new InvalidDataException("Invalid package.");
        long budget = 8L * 1024 * 1024;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sheets = 0;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName;
            if (!names.Add(name) || name.Split('/').Contains("..") || name.Contains('\\') || name.StartsWith('/') ||
                name.Contains("vba", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("externalLink", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("embeddings", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("activeX", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsupported package entry.");
            if (name.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && ++sheets > 1)
                throw new InvalidDataException("Use one worksheet.");
            using var input = entry.Open();
            using var copy = new MemoryStream();
            var xmlPart = name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
            var buffer = new byte[32768];
            for (int length; (length = input.Read(buffer)) > 0;)
            {
                budget -= length;
                if (budget < 0) throw new InvalidDataException("Workbook content exceeds budget.");
                if (xmlPart) copy.Write(buffer, 0, length);
            }
            if (copy.Length == 0) continue;
            copy.Position = 0;
            using var xml = XmlReader.Create(copy, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 8 * 1024 * 1024
            });
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element) continue;
                if (xml.LocalName == "f" || string.Equals(xml.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Formulas and external relationships are blocked.");
                if (xml.LocalName == "row" && int.TryParse(xml.GetAttribute("r"), out var row) && row > maxRows + 1)
                    throw new InvalidDataException("Worksheet row limit.");
            }
        }
    }
}
