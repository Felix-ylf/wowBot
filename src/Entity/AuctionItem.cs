namespace cn.felix.wowBot.Entity;

public class AuctionItem : Base
{
    public string Region { get; set; } = string.Empty;

    public string StaticNamespace { get; set; } = string.Empty;

    public long ApiItemId { get; set; }

    public string Locale { get; set; } = string.Empty;

    public string? Name { get; set; }

    public int? QualityId { get; set; }

    public int? ClassId { get; set; }

    public int? SubclassId { get; set; }

    public int? InventoryTypeId { get; set; }

    public int? ItemLevel { get; set; }

    public int? RequiredLevel { get; set; }

    public long? VendorSellPriceCopper { get; set; }

    public string? IconUrl { get; set; }

    public DateTime? ResolvedAtUtc { get; set; }

    public int? LookupHttpStatusCode { get; set; }

    public string? RawJson { get; set; }

    public override void Initialization()
    {
        base.Initialization();
    }
}
