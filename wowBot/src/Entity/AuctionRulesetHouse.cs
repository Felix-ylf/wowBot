namespace cn.felix.wowBot.Entity;

public class AuctionRulesetHouse : Base
{
    public long RulesetId { get; set; }

    public long HouseId { get; set; }

    public override void Initialization()
    {
        base.Initialization();
    }
}
