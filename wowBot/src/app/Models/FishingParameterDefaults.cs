using System.IO;

namespace cn.felix.wowBot.client.Models;

/// <summary>Fishing parameter defaults bundled with the application.</summary>
public sealed class FishingParameterDefaults
{
    public string? CastKey { get; init; }
    public string? InteractKey { get; init; }
    public double? AudioMatchThreshold { get; init; }
    public int? BiteTimeoutSeconds { get; init; }
    public int? MaxFish { get; init; }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(CastKey) || string.IsNullOrWhiteSpace(InteractKey)
            || AudioMatchThreshold is null or < 0.3 or > 0.9
            || BiteTimeoutSeconds is null or < 5 or > 300
            || MaxFish is null or < 0)
        {
            throw new InvalidDataException("Fishing parameter defaults are incomplete or invalid.");
        }
    }
}
