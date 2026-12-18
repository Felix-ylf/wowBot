namespace cn.felix.wowBot.Entity;

public class AuctionListing : Base
{
    public long SnapshotId { get; set; }

    public long VariantId { get; set; }

    public long ApiAuctionId { get; set; }

    public long Quantity { get; set; }

    public long? BidCopper { get; set; }

    public long? BuyoutCopper { get; set; }

    public long? UnitPriceCopper { get; set; }

    public string? TimeLeft { get; set; }

    public override void Initialization()
    {
        base.Initialization();
    }
}
