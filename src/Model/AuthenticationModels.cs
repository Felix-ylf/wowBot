namespace cn.felix.wowBot.Model.Authentication;

public sealed record LoginRequest(string Code, string Password);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record TokenResponse(string AccessToken, string RefreshToken, string TokenType,
    int ExpiresIn, DateTime AccessExpiresAtUtc, DateTime RefreshExpiresAtUtc);
