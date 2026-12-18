using Microsoft.Extensions.Configuration;
using cn.felix.wowBot.Helper.Config;

namespace cn.felix.wowBot.Agent.Redis;

public class RedisConfig : BaseConfig
{
    public const string SectionName = "RedisConfig";

    private readonly IConfigurationSection _ConfigurationSection;

    public RedisConfig(IConfiguration configuration)
    {
        _ConfigurationSection = configuration.GetSection(SectionName);
    }

    public string ConnectionString
    {
        get
        {
            return ReadString(_ConfigurationSection, "ConnectionString", string.Empty);
        }
    }
}