using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using cn.felix.wowBot.Agent.Database;
using cn.felix.wowBot.Entity;
using cn.felix.wowBot.Model.Authentication;

namespace cn.felix.wowBot.Service.Authentication;

public sealed class TokenService(DatabaseAgent database, UserAgent users, JwtSettings settings)
{
    public async Task<TokenResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrEmpty(request.Password)) return null;
        var user = await users.FindByCodeAsync(request.Code, cancellationToken);
        // Preserve the application's existing plaintext password contract.
        if (user is null || !string.Equals(user.Password, request.Password, StringComparison.Ordinal)) return null;
        var now = DateTime.UtcNow;
        var refresh = NewRefreshToken();
        var session = new AuthSession
        {
            UserId = user.Id,
            UserVersion = user.Version,
            CreatedByUserId = user.Id,
            UpdatedByUserId = user.Id,
            AccessTokenId = Guid.NewGuid(),
            RefreshTokenHash = Hash(refresh),
            CreatedAtUtc = now,
            AccessExpiresAtUtc = now.AddMinutes(settings.AccessTokenMinutes),
            RefreshExpiresAtUtc = now.AddDays(settings.RefreshTokenDays)
        };
        session.Initialization();
        session.CreatedAtUtc = session.UpdatedAtUtc = now;
        database.TAuthSession.Add(session);
        await database.SaveChangesAsync(cancellationToken);
        // The database generates the long primary key; issue sid only after it is available.
        return CreateResponse(user, session, refresh, now);
    }

    public async Task<TokenResponse?> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || refreshToken.Length > 256) return null;
        var hash = Hash(refreshToken);
        var now = DateTime.UtcNow;
        var session = await database.TAuthSession.AsNoTracking().SingleOrDefaultAsync(
            x => x.RefreshTokenHash == hash && !x.IsRevoked && x.RefreshExpiresAtUtc > now, cancellationToken);
        if (session is null) return null;
        var user = await users.FindByIdAsync(session.UserId, cancellationToken);
        if (user is null || user.Version != session.UserVersion) return null;

        var refresh = NewRefreshToken();
        var previousVersion = session.Version;
        session.Version = Guid.NewGuid();
        session.UpdatedByUserId = user.Id;
        session.UpdatedAtUtc = now;
        session.RefreshTokenHash = Hash(refresh);
        session.AccessTokenId = Guid.NewGuid();
        session.AccessExpiresAtUtc = now.AddMinutes(settings.AccessTokenMinutes);
        if (session.AccessExpiresAtUtc > session.RefreshExpiresAtUtc)
            session.AccessExpiresAtUtc = session.RefreshExpiresAtUtc;
        var response = CreateResponse(user, session, refresh, now);
        // Atomic compare-and-swap: refresh, logout and competing refresh requests cannot revive a session.
        var changed = await database.TAuthSession
            .Where(x => x.Id == session.Id && x.Version == previousVersion && x.RefreshTokenHash == hash && !x.IsRevoked
                && x.RefreshExpiresAtUtc > now
                && database.TUser.Any(u => u.Id == x.UserId && u.Version == x.UserVersion))
            .ExecuteUpdateAsync(update => update
                .SetProperty(x => x.RefreshTokenHash, session.RefreshTokenHash)
                .SetProperty(x => x.AccessTokenId, session.AccessTokenId)
                .SetProperty(x => x.Version, session.Version)
                .SetProperty(x => x.UpdatedByUserId, session.UpdatedByUserId)
                .SetProperty(x => x.UpdatedAtUtc, session.UpdatedAtUtc)
                .SetProperty(x => x.AccessExpiresAtUtc, session.AccessExpiresAtUtc), cancellationToken);
        return changed == 1 ? response : null;
    }

    public Task<bool> IsActiveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (!long.TryParse(principal.FindFirstValue("sid"), NumberStyles.None, CultureInfo.InvariantCulture, out var sessionId)
            || sessionId <= 0
            || !Guid.TryParse(principal.FindFirstValue("jti"), out var tokenId)
            || !long.TryParse(principal.FindFirstValue("sub"), out var userId)) return Task.FromResult(false);
        var now = DateTime.UtcNow;
        return database.TAuthSession.AsNoTracking().AnyAsync(x => x.Id == sessionId
            && x.UserId == userId && x.AccessTokenId == tokenId && !x.IsRevoked && x.AccessExpiresAtUtc > now
            && database.TUser.Any(u => u.Id == x.UserId && u.Version == x.UserVersion), cancellationToken);
    }

    public Task<int> RevokeSessionAsync(long userId, long sessionId, CancellationToken cancellationToken)
        => database.TAuthSession.Where(x => x.UserId == userId && x.Id == sessionId && !x.IsRevoked)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.IsRevoked, true)
                .SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow)
                .SetProperty(x => x.UpdatedByUserId, userId)
                .SetProperty(x => x.Version, Guid.NewGuid()), cancellationToken);

    public Task<int> RevokeAllAsync(long userId, long actingUserId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var version = Guid.NewGuid();
        return database.TAuthSession.Where(x => x.UserId == userId && !x.IsRevoked)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.IsRevoked, true)
                .SetProperty(x => x.UpdatedByUserId, actingUserId)
                .SetProperty(x => x.UpdatedAtUtc, now)
                .SetProperty(x => x.Version, version), cancellationToken);
    }

    private TokenResponse CreateResponse(User user, AuthSession session, string refresh, DateTime now)
    {
        var claims = new Dictionary<string, object>
        {
            ["sub"] = user.Id.ToString(CultureInfo.InvariantCulture),
            ["name"] = user.Name,
            ["sid"] = session.Id.ToString(CultureInfo.InvariantCulture),
            ["jti"] = session.AccessTokenId.ToString()
        };
        if (user.IsSystemDefault) claims["role"] = "Administrator";
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            Claims = claims,
            IssuedAt = now,
            NotBefore = now,
            Expires = session.AccessExpiresAtUtc,
            SigningCredentials = new SigningCredentials(settings.SecurityKey, SecurityAlgorithms.HmacSha256)
        });
        return new TokenResponse(token, refresh, "Bearer", (int)(session.AccessExpiresAtUtc - now).TotalSeconds,
            session.AccessExpiresAtUtc, session.RefreshExpiresAtUtc);
    }

    private static string NewRefreshToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
