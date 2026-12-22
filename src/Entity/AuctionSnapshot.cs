namespace cn.felix.wowBot.Entity;

public class AuctionSnapshot : Base
{
    public long BatchId { get; set; }

    public long RulesetHouseId { get; set; }

    public AuctionSourceType SourceType { get; set; }

    public string Namespace { get; set; } = string.Empty;

    public string RequestUrl { get; set; } = string.Empty;

    public DateTime FetchedAtUtc { get; set; }

    public DateTime? SourceModifiedAtUtc { get; set; }

    public string? ETag { get; set; }

    public int? HttpStatusCode { get; set; }

    public AuctionCollectionStatus Status { get; set; }

    public long ListingCount { get; set; }

    public string? ContentHash { get; set; }

    public string? RawJson { get; set; }

    public string? ErrorMessage { get; set; }

    public long? ReusedSnapshotId { get; set; }

    public override void Initialization()
    {
        base.Initialization();
    }
}
