using Prism.Mvvm;

namespace cn.felix.wowBot.Client.Models;

public sealed class AuctionBatchOption(long id, string label, long listings) : BindableBase
{
    private bool _isSelected;
    public long Id { get; } = id;
    public string Label { get; } = label;
    public long Listings { get; } = listings;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

public sealed record AuctionListingRow(long ListingId, string Name, long ItemId, int? QualityId, int? ItemLevel,
    string Variant, long Quantity, long? BuyoutCopper, long? UnitPriceCopper, long? ComparableUnitPriceCopper, string? TimeLeft,
    string House, string Region, DateTime FetchedAtUtc)
{
    public string DisplayPrice => UnitPriceCopper is long unit
        ? $"{unit / 10000:N0}金 {unit % 10000 / 100:N0}银 {unit % 100:N0}铜 / 件"
        : BuyoutCopper is long total
            ? $"{total / 10000:N0}金 {total % 10000 / 100:N0}银 {total % 100:N0}铜"
            : "未标价";
    public string Quality => QualityId switch { 1 => "普通", 2 => "优秀", 3 => "精良", 4 => "史诗", 5 => "传说", 6 => "神器", 7 => "传家宝", _ => "未识别" };
}
