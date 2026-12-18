namespace cn.felix.wowBot.Entity;

public class AuthSession : Base
{
    public long UserId { get; set; }

    public Guid UserVersion { get; set; }

    public Guid AccessTokenId { get; set; }

    public string RefreshTokenHash { get; set; }

    public DateTime AccessExpiresAtUtc { get; set; }

    public DateTime RefreshExpiresAtUtc { get; set; }

    public bool IsRevoked { get; set; }

    public override void Initialization()
    {
        base.Initialization();
    }
}
