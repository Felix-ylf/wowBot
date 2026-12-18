using StackExchange.Redis;

namespace cn.felix.wowBot.Agent.Redis;

public class RedisConnectionFactory
{
    private readonly RedisConfig _Config;

    private IConnectionMultiplexer _Connection;

    public RedisConnectionFactory(RedisConfig config)
    {
        _Config = config;
    }

    public async Task<IConnectionMultiplexer> GetConnectionAsync()
    {
        try
        {
            return await ConnectionAsync();
        }
        catch
        {
            throw;
        }
    }

    public async Task<IDatabase> GetDatabase(int database)
    {
        if (database < -1)
        {
            throw new ArgumentOutOfRangeException(nameof(database));
        }

        try
        {
            await ConnectionAsync();
            return _Connection.GetDatabase(database);
        }
        catch
        {
            throw;
        }
    }

    private async Task<IConnectionMultiplexer> ConnectionAsync()
    {
        if (_Connection != null)
        {
            return _Connection;
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(_Config.ConnectionString);

        _Connection = await ConnectionMultiplexer.ConnectAsync(_Config.ConnectionString);

        return _Connection;
    }
}