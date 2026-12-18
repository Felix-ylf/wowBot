namespace cn.felix.wowBot.Client.Services;

/// <summary>Shared rules for the virtual keyboard, including aliases for persisted keys.</summary>
public static class KeyChoices
{
    public static bool IsAvailable(string key, bool isShortcut, IEnumerable<string> unavailable)
    {
        if (!InputService.TryGetVirtualKey(key, out var code) || (isShortcut && code == 0x7B)) return false;
        return !unavailable.Any(other => InputService.TryGetVirtualKey(other, out var otherCode) && code == otherCode);
    }
}
