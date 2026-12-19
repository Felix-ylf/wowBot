namespace cn.felix.wowBot.Model.Auctions;

public sealed record AuctionProductResponse(long VariantId, long ItemId, string Name, string Region,
    string GameVersion, long HouseId, string House, string Namespace);
public sealed record AuctionTrendPoint(DateTime TimeUtc, decimal MinimumCopper, decimal AverageCopper, long Quantity);
public sealed record AuctionProductReport(IReadOnlyList<AuctionTrendPoint> Points);
