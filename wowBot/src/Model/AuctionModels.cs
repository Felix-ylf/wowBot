namespace cn.felix.wowBot.Model.Auctions;

public sealed record AuctionBatchResponse(long Id, string Region, DateTime StartedAtUtc, DateTime? CompletedAtUtc,
    int Status, int ExpectedSnapshotCount, int SuccessfulSnapshotCount, long ListingCount);

public sealed record AuctionListingResponse(long Id, long ItemId, string Name, int? QualityId,
    int? ItemLevel, long VariantId, long Quantity,
    long? UnitPriceCopper, string House, string Region, DateTime FetchedAtUtc);

public sealed record AuctionPageResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
