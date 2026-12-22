using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace cn.felix.wowBot.Service.Authentication;

public sealed class JwtSettings
{
    public string Issuer { get; init; } = "wowbot";
    public string Audience { get; init; } = "wowbot-api";
    public int AccessTokenMinutes { get; init; } = 30;
    public int RefreshTokenDays { get; init; } = 7;
    public string SigningKey { get; init; } = "";
    public SymmetricSecurityKey SecurityKey { get; private set; } = null!;

    public static JwtSettings Load(IConfiguration configuration, IHostEnvironment environment)
    {
        var settings = configuration.GetSection("Jwt").Get<JwtSettings>() ?? new();
        if (string.IsNullOrWhiteSpace(settings.Issuer) || string.IsNullOrWhiteSpace(settings.Audience)
            || settings.AccessTokenMinutes is < 1 or > 1440 || settings.RefreshTokenDays is < 1 or > 365)
            throw new InvalidOperationException("Jwt 配置无效：签发者、接收者和有效期必须正确配置。");
        byte[] key;
        if (string.IsNullOrWhiteSpace(settings.SigningKey) && environment.IsDevelopment())
            key = RandomNumberGenerator.GetBytes(32);
        else
        {
            try { key = Convert.FromBase64String(settings.SigningKey); }
            catch (FormatException) { throw new InvalidOperationException("Jwt:SigningKey 必须是 Base64 编码的随机密钥。"); }
            if (key.Length < 32) throw new InvalidOperationException("请配置 Jwt:SigningKey，Base64 解码后至少 32 字节。");
        }
        settings.SecurityKey = new SymmetricSecurityKey(key);
        return settings;
    }
}
