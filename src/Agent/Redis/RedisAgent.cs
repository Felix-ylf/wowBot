using StackExchange.Redis;

namespace cn.felix.wowBot.Agent.Redis;

public class RedisAgent : IDisposable, IAsyncDisposable
{
    private readonly RedisConnectionFactory _ConnectionFactory;

    private int _Disposed;

    #region Database
    private IDatabase _Database;

    public IDatabase Database
    {
        get
        {
            return _Database;
        }
    }
    #endregion

    public RedisAgent(RedisConnectionFactory connectionFactory)
    {
        _ConnectionFactory = connectionFactory;
    }

    public async Task OpenAsync(int database)
    {
        if (_Database != null)
        {
            return;
        }

        _Database = await _ConnectionFactory.GetDatabase(database);
    }

    public async Task CloseAsync(int database)
    {
        _Database = null;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) == 0)
        {
            _Database = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) == 0)
        {
            _Database = null;
        }
    }
}