namespace cn.felix.wowBot.Entity;

public class AuctionItemVariant : Base
{
    public string Region { get; set; } = string.Empty;

    public string GameVersion { get; set; } = string.Empty;

    public long ApiItemId { get; set; }

    public string VariantHash { get; set; } = string.Empty;

    public int? Context { get; set; }

    public string? BonusListsJson { get; set; }

    public string? ModifiersJson { get; set; }

    public string RawItemJson { get; set; } = string.Empty;

    public override void Initialization()
    {
        base.Initialization();
    }
}
