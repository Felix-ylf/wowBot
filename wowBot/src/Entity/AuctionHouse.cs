namespace cn.felix.wowBot.Entity;

public class AuctionHouse : Base
{
    public string Region { get; set; } = string.Empty;

    public long ApiHouseId { get; set; }

    public string Name { get; set; } = string.Empty;

    public override void Initialization()
    {
        base.Initialization();
    }
}
