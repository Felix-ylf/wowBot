using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using cn.felix.wowBot.Service.Users;
using cn.felix.wowBot.Model.Authentication;

namespace cn.felix.wowBot.Service.Authentication;

[ApiController]
[Route("api/auth")]
public sealed class AuthenticationController(UserManagementService users, TokenService tokens) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<TokenResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await tokens.LoginAsync(request, cancellationToken);
        return result is null ? Unauthorized(new { error = "账号或密码错误。" }) : Ok(result);
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<TokenResponse>> Refresh(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await tokens.RefreshAsync(request.RefreshToken, cancellationToken);
        return result is null ? Unauthorized(new { error = "刷新凭证无效或已过期，请重新登录。" }) : Ok(result);
    }

    [Authorize]
    [HttpGet("me")]
    public IActionResult Me() => Ok(new { name = User.Identity?.Name });
    [Authorize]
    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken cancellationToken)
    {
        if (!long.TryParse(User.FindFirstValue("sub"), out var userId)) return Unauthorized();
        await users.LogoutAsync(userId, cancellationToken);
        return NoContent();
    }
    /// <summary>Revoke the current session.</summary>
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!long.TryParse(User.FindFirstValue("sub"), out var userId)) return Unauthorized();
        if (!long.TryParse(User.FindFirstValue("sid"), out var sessionId)) return Unauthorized();
        await tokens.RevokeSessionAsync(userId, sessionId, cancellationToken);
        return NoContent();
    }
}
