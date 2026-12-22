using Microsoft.Extensions.Configuration;
using cn.felix.wowBot.Helper.Config;

namespace cn.felix.wowBot.Agent.Database;

public class DatabaseConfig : BaseConfig
{
    public const string SectionName = "DatabaseConfig";

    private readonly IConfigurationSection _ConfigurationSection;

    public DatabaseConfig(IConfiguration configuration)
    {
        _ConfigurationSection = configuration.GetSection(SectionName);
    }

    public DatabaseTypeEnum DatabaseType
    {
        get
        {
            return ReadEnum(_ConfigurationSection, "DatabaseType", DatabaseTypeEnum.Sqlite);
        }
    }

    public string ConnectionString
    {
        get
        {
            return ReadString(_ConfigurationSection, "ConnectionString", string.Empty);
        }
    }
}