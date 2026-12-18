using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using cn.felix.wowBot.Model.Users;

namespace cn.felix.wowBot.Service.Users;

[ApiController]
[Route("api/users")]
public sealed class UsersController(UserManagementService service) : ControllerBase
{
    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<UserResponse>> GetMe(CancellationToken cancellationToken)
    {
        if (!long.TryParse(User.FindFirstValue("sub"), out var id)) return Unauthorized();
        var user = await service.GetAsync(id, cancellationToken);
        return user is null ? Unauthorized() : Ok(user);
    }

    [Authorize(Policy = "Administrator")]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<UserResponse>>> List(CancellationToken cancellationToken) =>
        Ok(await service.ListAsync(cancellationToken));

    [Authorize(Policy = "Administrator")]
    [HttpGet("{id:long}")]
    public async Task<ActionResult<UserResponse>> GetById(long id, CancellationToken cancellationToken)
    {
        var user = await service.GetAsync(id, cancellationToken);
        return user is null ? NotFound() : Ok(user);
    }

    [Authorize(Policy = "Administrator")]
    [HttpPost]
    public async Task<ActionResult<UserResponse>> Create(
        [FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        if (!long.TryParse(User.FindFirstValue("sub"), out var actingUserId)) return Unauthorized();
        try
        {
            var user = await service.CreateAsync(request, actingUserId, cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = user.Id }, user);
        }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
        catch (UserCodeAlreadyExistsException ex) { return Conflict(new { error = ex.Message }); }
    }

    [Authorize(Policy = "Administrator")]
    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        if (!long.TryParse(User.FindFirstValue("sub"), out var actingUserId)) return Unauthorized();
        try
        {
            return await service.DeleteAsync(id, actingUserId, cancellationToken) ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [Authorize(Policy = "Administrator")]
    [HttpPut("{id:long}/password")]
    public async Task<IActionResult> ChangePassword(
        long id, [FromBody] ChangeUserPasswordRequest request, CancellationToken cancellationToken)
    {
        if (!long.TryParse(User.FindFirstValue("sub"), out var actingUserId)) return Unauthorized();
        try
        {
            return await service.ChangePasswordAsync(id, request.Password, actingUserId, cancellationToken)
                ? NoContent()
                : NotFound();
        }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }
}
