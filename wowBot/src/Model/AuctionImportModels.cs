using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace cn.felix.wowBot.Model.Auctions;

public sealed class AuctionImportRequest
{
    public string Region { get; set; } = "cn";
    public AuctionExport Export { get; set; } = new();
    public void Validate()
    {
        if (Region is not ("cn" or "us" or "eu" or "kr" or "tw")) throw new ValidationException("请选择有效区域。");
        if (Export is null) throw new ValidationException("缺少插件导出数据。");
        Export.Validate();
    }
}

public sealed class AuctionExport
{
    public int SchemaVersion { get; set; }
    public string ScanId { get; set; } = "";
    public long CapturedAt { get; set; }
    public string Realm { get; set; } = "";
    public string Faction { get; set; } = "";
    public string Locale { get; set; } = "";
    public string GameVersion { get; set; } = "";
    public string Source { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string? ClientVersion { get; set; }
    public string? ClientBuild { get; set; }
    public int InterfaceVersion { get; set; }
    public int SourceCount { get; set; }
    public int SkippedCount { get; set; }
    public List<AuctionExportListing> Listings { get; set; } = [];

    public void Validate()
    {
        if (SchemaVersion is not (1 or 2 or 3) || Source != "AuctionatorDT" || GameVersion != "forever"
            || Coverage != "auctionator-full-scan-results") throw new ValidationException("仅支持 AuctionatorDT v1/v2/v3 无限版本全量扫描导出。");
        CheckText(ScanId, 128, "扫描编号"); CheckText(Realm, 128, "服务器"); CheckText(Faction, 32, "阵营");
        if (Locale is null || !Regex.IsMatch(Locale, "^[a-z]{2}[A-Z]{2}$")) throw new ValidationException("语言标识无效。");
        if (CapturedAt < 946684800 || CapturedAt > DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds())
            throw new ValidationException("扫描时间无效，请检查电脑时间或重新扫描。");
        if (Listings is null || Listings.Count < 1) throw new ValidationException("导入需包含至少 1 条挂单。");
        if (SkippedCount < 0 || SourceCount < 1 || Listings.Count > SourceCount)
            throw new ValidationException("扫描数量与导出内容不一致。");
        long represented = SkippedCount;
        var indices = new HashSet<long>();
        foreach (var row in Listings)
        {
            if (row is null || row.SourceIndex < 1 || row.SourceIndex > SourceCount || !indices.Add(row.SourceIndex))
                throw new ValidationException("挂单行号无效或重复。");
            if (row.ItemId <= 0 || row.Quantity <= 0 || row.BidCopper < 0 || row.BuyoutCopper <= 0
                || row.QualityId is < 0 or > 10 || row.ItemLevel < 0 || row.RequiredLevel < 0
                || row.ClassId < 0 || row.SubclassId < 0 || row.VendorSellPriceCopper < 0)
                throw new ValidationException($"第 {row.SourceIndex} 行的数量、价格或物品属性无效。");
            if (SchemaVersion == 2 && (row.SourceListingCount < 1 || row.PriceCopper < 0 || row.PriceQuantity < 1
                || row.PriceCopper > 9007199254740991L || row.Quantity > 9007199254740991L
                || row.PriceQuantity > row.Quantity || row.Quantity % row.PriceQuantity != 0
                || row.SourceListingCount > row.Quantity))
                throw new ValidationException("汇总价格或来源数量无效。");
            if (SchemaVersion == 3 && (row.SourceListingCount < 1 || row.SourceListingCount > row.Quantity
                || row.UnitPriceCopper < 0 || row.UnitPriceCopper > 9007199254740991L || row.Quantity > 9007199254740991L))
                throw new ValidationException("整数铜币单价或汇总数量无效。");
            represented = checked(represented + (SchemaVersion == 1 ? 1 : row.SourceListingCount));
            CheckText(row.ItemLink, 4096, "物品链接");
            var match = Regex.Match(row.ItemLink, @"\|H(item:(\d+)[^|]*)\|h", RegexOptions.CultureInvariant);
            if (!match.Success || !long.TryParse(match.Groups[2].Value, out var id) || id != row.ItemId)
                throw new ValidationException($"第 {row.SourceIndex} 行物品链接与 ID 不一致。");
            if (row.Name?.Length > 256 || row.TimeLeft?.Length > 32) throw new ValidationException("物品名称或时限过长。");
        }
        if (represented != SourceCount) throw new ValidationException("扫描数量与导出内容不一致。");
    }

    private static void CheckText(string? value, int length, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > length) throw new ValidationException($"{label}为空或过长。");
    }
}

public sealed class AuctionExportListing
{
    public long SourceIndex { get; set; }
    public long SourceListingCount { get; set; } = 1;
    // 仅用于读取旧 v2 导出。
    public long PriceCopper { get; set; }
    public long PriceQuantity { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore]
    public long? AnalysisUnitPrice => UnitPriceCopper;
    public long? UnitPriceCopper { get; set; }
    public long ItemId { get; set; }
    public string ItemLink { get; set; } = "";
    public string? Name { get; set; }
    public int? QualityId { get; set; }
    public long Quantity { get; set; }
    public long? BidCopper { get; set; }
    public long? BuyoutCopper { get; set; }
    public string? TimeLeft { get; set; }
    public int? ItemLevel { get; set; }
    public int? RequiredLevel { get; set; }
    public int? ClassId { get; set; }
    public int? SubclassId { get; set; }
    public long? VendorSellPriceCopper { get; set; }
    public JsonElement? RawAuctionInfo { get; set; }
}

public sealed record AuctionImportResponse(long BatchId, long SnapshotId, int ListingCount, bool AlreadyImported);
