using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace cn.felix.wowBot.Agent.Database;

public static class DatabaseExtension
{
    public static IServiceCollection AddDatabase(this IServiceCollection @this, IConfiguration configuration)
    {
        DatabaseConfig config = new DatabaseConfig(configuration);

        @this.TryAddSingleton<DatabaseConfig>(config);
        @this.AddDbContext<DatabaseAgent>(options => options.UseDatabase(config));

        return @this;
    }

    private static DbContextOptionsBuilder UseDatabase(this DbContextOptionsBuilder @this, DatabaseConfig config)
    {
        switch (config.DatabaseType)
        {
            case DatabaseTypeEnum.Oracle:
                @this.UseOracle(config.ConnectionString);
                break;
            case DatabaseTypeEnum.PostgreSql:
                @this.UseNpgsql(config.ConnectionString);
                break;
            case DatabaseTypeEnum.Sqlite:
                @this.UseSqlite(config.ConnectionString);
                break;
            case DatabaseTypeEnum.SqlServer:
                @this.UseSqlServer(config.ConnectionString);
                break;
            case DatabaseTypeEnum.MySql:
                @this.UseMySQL(config.ConnectionString);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(config.DatabaseType), config.DatabaseType, "Unsupported database provider.");
        }

        return @this;
    }
}