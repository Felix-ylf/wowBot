namespace cn.felix.wowBot.Entity;

public abstract class Base : IBase
{
    public long Id { get; set; }

    public bool IsSystemDefault { get; set; }

    public long CreatedByUserId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public long UpdatedByUserId { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public Guid Version { get; set; }

    public override void Initialization()
    {
        IsSystemDefault = false;
        CreatedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = DateTime.UtcNow;
        Version = Guid.NewGuid();
    }
}