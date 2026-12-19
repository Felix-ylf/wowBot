using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using cn.felix.wowBot.Model.Auctions;

namespace cn.felix.wowBot.Client.Services;

public static class AuctionExportReader
{
    private const string MissingExportMessage = "文件没有唯一有效的 AuctionatorDT_Export 导出数据。请确认启用 AuctionatorDT 插件，完成全量扫描，等到“已准备 N 条挂单”后 /reload，再读取账号 SavedVariables 目录中的 AuctionatorDT.lua。";
    private static readonly Regex ExportPattern = new("(?m)^\\s*AuctionatorDT_Export\\s*=\\s*\"([0-9a-fA-F]+)\"\\s*$",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<AuctionExport> ReadAsync(string path, CancellationToken cancellationToken = default, string? realmIfMissing = null)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        if (Path.GetExtension(path).Equals(".lua", StringComparison.OrdinalIgnoreCase))
        {
            // Do not retain the entire price database or require it to be UTF-8.
            // Skip only a UTF-8 BOM; automatic encoding detection would decode binary caches.
            var prefix = new byte[3];
            var prefixLength = await stream.ReadAsync(prefix, cancellationToken);
            stream.Position = prefixLength == 3 && prefix.AsSpan().SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }) ? 3 : 0;
            using var reader = new StreamReader(stream, Encoding.Latin1, false, 65536, leaveOpen: true);
            string? json = null;
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                var match = ExportPattern.Match(line);
                if (!match.Success) continue;
                if (json is not null) throw new InvalidDataException(MissingExportMessage);
                json = DecodeHex(match.Groups[1].Value);
            }
            return Parse(json ?? throw new InvalidDataException(MissingExportMessage), false, realmIfMissing);
        }

        using var jsonReader = new StreamReader(stream, new UTF8Encoding(false, true), false, 65536, leaveOpen: true);
        try
        {
            return Parse((await jsonReader.ReadToEndAsync(cancellationToken)).TrimStart('\uFEFF'), false, realmIfMissing);
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException("导出 JSON 不是有效的 UTF-8 数据，请重新扫描并 /reload 后重试。", ex);
        }
    }

    public static AuctionExport Parse(string text, bool savedVariables, string? realmIfMissing = null)
    {
        if (savedVariables)
        {
            var matches = ExportPattern.Matches(text);
            if (matches.Count != 1) throw new InvalidDataException(MissingExportMessage);
            text = DecodeHex(matches[0].Groups[1].Value);
        }
        var export = JsonSerializer.Deserialize<AuctionExport>(text, JsonOptions)
            ?? throw new InvalidDataException("导出内容为空。");
        if (string.IsNullOrWhiteSpace(export.Realm))
        {
            if (string.IsNullOrWhiteSpace(realmIfMissing))
                throw new InvalidDataException("导出文件缺少服务器名称，请填写“服务器名称补充”后重新读取。");
            export.Realm = realmIfMissing.Trim();
        }
        export.Validate();
        return export;
    }

    private static string DecodeHex(string hex)
    {
        if (hex.Length % 2 != 0) throw new InvalidDataException("导出数据不完整，请重新 /reload。");
        return DecodeJson(Convert.FromHexString(hex));
    }

    private static string DecodeJson(byte[] bytes)
    {
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException("导出 JSON 不是有效的 UTF-8 数据，请重新扫描并 /reload 后重试。", ex);
        }
    }
}
