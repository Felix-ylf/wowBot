using Microsoft.Extensions.Configuration;

namespace cn.felix.wowBot.Helper.Config;

public abstract class BaseConfig
{
    protected bool ReadBool(IConfigurationSection configurationSection, string key, bool defaultValue)
    {
        var value = configurationSection[key];
        if (value is null)
        {
            return defaultValue;
        }

        return bool.TryParse(value, out var result) ? result : defaultValue;
    }

    protected ushort ReadUshort(IConfigurationSection configurationSection, string key, ushort defaultValue)
    {
        var value = configurationSection[key];
        if (value is null)
        {
            return defaultValue;
        }

        return ushort.TryParse(value, out var result) ? result : defaultValue;
    }

    protected int ReadInt(IConfigurationSection configurationSection, string key, int defaultValue)
    {
        var value = configurationSection[key];
        if (value is null)
        {
            return defaultValue;
        }

        return int.TryParse(value, out var result) ? result : defaultValue;
    }

    protected string ReadString(IConfigurationSection configurationSection, string key, string defaultValue)
    {
        var value = configurationSection[key];
        if (value is null)
        {
            return defaultValue;
        }

        return value;
    }

    protected T ReadEnum<T>(IConfigurationSection configurationSection, string key, T defaultValue) where T : struct, Enum
    {
        var value = configurationSection[key];
        if (value is null)
        {
            return defaultValue;
        }

        return Enum.TryParse<T>(value, out var result) ? result : defaultValue;
    }
}