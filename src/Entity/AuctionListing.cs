namespace cn.felix.wowBot.Entity;
/// <summary>同一快照、变体和一口单价的数量汇总；单价按整数铜币保存。</summary>
public class AuctionListing : Base
{
    public long SnapshotId { get; set; }
    public long VariantId { get; set; }
    public long Quantity { get; set; }
    // null 表示未标价；0 表示不足一铜向下取整后的单价。
    public long? UnitPriceCopper { get; set; }
}
