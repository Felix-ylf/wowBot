namespace cn.felix.wowBot.Entity;

public class User : Base
{
    public string Code { get; set; }

    public string Password { get; set; }

    public string Name { get; set; }

    public override void Initialization()
    {
        base.Initialization();
    }
}
