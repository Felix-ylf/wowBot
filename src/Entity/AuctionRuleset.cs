namespace cn.felix.wowBot.Entity;

public class AuctionRuleset : Base
{
    public string Region { get; set; } = string.Empty;

    public long ApiRulesetId { get; set; }

    public string Name { get; set; } = string.Empty;

    public override void Initialization()
    {
        base.Initialization();
    }
}
