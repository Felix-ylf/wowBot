using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using cn.felix.wowBot.Model.Auctions;

namespace cn.felix.wowBot.Client.Services;

public static class AuctionExportReader
{
    public const int MaximumFileBytes = 128 * 1024 * 1024;
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<AuctionExport> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        if (stream.Length > MaximumFileBytes) throw new InvalidDataException("文件超过 128 MB，请使用单次扫描 JSON 导出。");
        var bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        // Strict UTF-8; never load or execute any Lua code.
        var text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
        return Parse(text, Path.GetExtension(path).Equals(".lua", StringComparison.OrdinalIgnoreCase));
    }

    public static AuctionExport Parse(string text, bool savedVariables)
    {
        if (savedVariables)
        {
            var matches = Regex.Matches(text, "(?m)^\\s*AuctionatorDT_Export\\s*=\\s*\"([0-9a-fA-F]+)\"\\s*$",
                RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
            if (matches.Count != 1) throw new InvalidDataException("文件没有唯一有效的 AuctionatorDT 导出。请完成扫描并在游戏中 /reload 后重试。");
            var hex = matches[0].Groups[1].Value;
            if (hex.Length % 2 != 0) throw new InvalidDataException("导出数据不完整，请重新 /reload。");
            text = new UTF8Encoding(false, true).GetString(Convert.FromHexString(hex));
        }
        if (Encoding.UTF8.GetByteCount(text) > 48 * 1024 * 1024) throw new InvalidDataException("导出 JSON 超过 48 MB，无法单次提交。");
        var export = JsonSerializer.Deserialize<AuctionExport>(text, JsonOptions)
            ?? throw new InvalidDataException("导出内容为空。");
        export.Validate();
        return export;
    }
}
