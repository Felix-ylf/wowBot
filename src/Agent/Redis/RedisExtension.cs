using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace cn.felix.wowBot.Agent.Redis;

public static class RedisExtension
{
    public static IServiceCollection AddRedis(this IServiceCollection @this, IConfiguration configuration)
    {
        @this.TryAddSingleton<RedisConfig>();
        @this.TryAddSingleton<RedisConnectionFactory>();
        @this.TryAddScoped<RedisAgent>();

        return @this;
    }
}