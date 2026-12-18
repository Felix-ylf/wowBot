namespace cn.felix.wowBot.Entity;

public class AuctionCollectionBatch : Base
{
    public string Region { get; set; } = string.Empty;

    public DateTime StartedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public AuctionCollectionStatus Status { get; set; }

    public int ExpectedSnapshotCount { get; set; }

    public int SuccessfulSnapshotCount { get; set; }

    public string? ErrorMessage { get; set; }

    public override void Initialization()
    {
        base.Initialization();
    }
}
