namespace cn.felix.wowBot.Agent.Redis;

public class RedisScript
{
    public const string Script_01 = """
        local value = redis.call('GET', KEYS[1])
        if not value then redis.call('SET', KEYS[1], ARGV[1]); return ARGV[1] end
        return value
        """;

    public const string Script_02 = """
        if redis.call('GET', KEYS[1]) ~= ARGV[1] then return 0 end
        if ARGV[2] ~= '' and redis.call('GET', KEYS[2]) ~= ARGV[2] then return 0 end
        for i = 3, #KEYS do
            if redis.call('EXISTS', KEYS[i]) == 1 then return 0 end
        end
        for i = 3, #KEYS do
            redis.call('SET', KEYS[i], ARGV[(i - 3) * 2 + 3], 'PX', ARGV[(i - 3) * 2 + 4])
        end
        if ARGV[2] ~= '' then redis.call('DEL', KEYS[2]) end
        return 1
        """;

    public const string Script_03 = """
        local account = redis.call('INCR', KEYS[1])
        if account == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[1]) end
        local address = redis.call('INCR', KEYS[2])
        if address == 1 then redis.call('PEXPIRE', KEYS[2], ARGV[1]) end
        if account > tonumber(ARGV[2]) or address > tonumber(ARGV[3]) then return 0 end
        return 1
        """;

    public const string Script_04 = """
        redis.replicate_commands()
        if redis.call('GET', KEYS[1]) ~= ARGV[1] then return 0 end
        if ARGV[2] ~= '' and redis.call('GET', KEYS[2]) ~= ARGV[2] then return 0 end
        for i = 4, #KEYS do
            if redis.call('EXISTS', KEYS[i]) == 1 then return 0 end
        end
        local time = redis.call('TIME')
        local now = tonumber(time[1]) * 1000 + math.floor(tonumber(time[2]) / 1000)
        redis.call('ZREMRANGEBYSCORE', KEYS[3], '-inf', now)
        local current = redis.call('ZSCORE', KEYS[3], ARGV[3])
        local limit = tonumber(ARGV[5])
        if ARGV[6] ~= '1' and not current and limit >= 0 and redis.call('ZCARD', KEYS[3]) >= limit then
            return 2
        end
        local expiry = tonumber(ARGV[4])
        if current and tonumber(current) > expiry then expiry = tonumber(current) end
        redis.call('ZADD', KEYS[3], expiry, ARGV[3])
        local latest = redis.call('ZREVRANGE', KEYS[3], 0, 0, 'WITHSCORES')
        if #latest > 0 then redis.call('PEXPIREAT', KEYS[3], tonumber(latest[2])) end
        for i = 4, #KEYS do
            redis.call('SET', KEYS[i], ARGV[(i - 4) * 2 + 7], 'PX', ARGV[(i - 4) * 2 + 8])
        end
        if ARGV[2] ~= '' then redis.call('DEL', KEYS[2]) end
        return 1
        """;

    public const string Script_05 = """
        redis.call('SET', KEYS[1], ARGV[1])
        redis.call('ZREM', KEYS[2], ARGV[2])
        local latest = redis.call('ZREVRANGE', KEYS[2], 0, 0, 'WITHSCORES')
        if #latest == 0 then
            redis.call('DEL', KEYS[2])
        else
            redis.call('PEXPIREAT', KEYS[2], tonumber(latest[2]))
        end
        return 1
        """;
}