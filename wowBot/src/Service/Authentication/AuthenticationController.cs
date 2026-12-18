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

    /// <summary>Revoke all active tokens for the current account.</summary>
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!long.TryParse(User.FindFirstValue("sub"), out var userId)) return Unauthorized();
        await users.LogoutAsync(userId, cancellationToken);
        return NoContent();
    }
}
