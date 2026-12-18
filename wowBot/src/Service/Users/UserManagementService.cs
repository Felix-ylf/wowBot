using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using cn.felix.wowBot.Service.Authentication;
using cn.felix.wowBot.Agent.Database;
using cn.felix.wowBot.Model.Users;

namespace cn.felix.wowBot.Service.Users;

public sealed class UserManagementService(UserAgent users, TokenService tokens)
{
    private static readonly Regex UserCodePattern = new("^[A-Za-z0-9_.-]{1,20}$", RegexOptions.Compiled);

    public async Task<UserResponse?> GetAsync(long id, CancellationToken cancellationToken) =>
        ToResponse(await users.FindByIdAsync(id, cancellationToken));

    public async Task<IReadOnlyList<UserResponse>> ListAsync(CancellationToken cancellationToken) =>
        (await users.ListAsync(cancellationToken)).Select(user => new UserResponse(
            user.Id, user.Code, user.Name, user.IsSystemDefault, user.CreatedAtUtc)).ToArray();

    public async Task<UserResponse> CreateAsync(CreateUserRequest request, long createdByUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Code) || !UserCodePattern.IsMatch(request.Code))
            throw new ArgumentException("账号须为 1 到 20 位英文字母、数字、点、下划线或连字符。");
        if (string.IsNullOrEmpty(request.Password) || request.Password.Length > 128)
            throw new ArgumentException("密码长度须为 1 到 128 个字符。");
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 50)
            throw new ArgumentException("名称须为 1 到 50 个字符。");
        if (await users.FindByCodeAsync(request.Code, cancellationToken) is not null)
            throw new UserCodeAlreadyExistsException();

        try
        {
            var created = await users.CreateAsync(request.Code, request.Password, request.Name, createdByUserId, cancellationToken);
            return new UserResponse(created.Id, created.Code, created.Name, created.IsSystemDefault, created.CreatedAtUtc);
        }
        catch (DbUpdateException ex)
        {
            throw new UserCodeAlreadyExistsException(ex);
        }
    }

    public async Task LogoutAsync(long userId, CancellationToken cancellationToken)
    {
        await tokens.RevokeAllAsync(userId, userId, cancellationToken);
    }

    public async Task<bool> DeleteAsync(long id, long actingUserId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(id, cancellationToken);
        if (user is null) return false;
        if (user.Id == actingUserId) throw new InvalidOperationException("不能删除当前登录的管理员账号。");
        if (user.IsSystemDefault) throw new InvalidOperationException("不能删除系统默认账号。");

        await tokens.RevokeAllAsync(id, actingUserId, cancellationToken);

        return await users.DeleteAsync(id, cancellationToken);
    }

    public async Task<bool> ChangePasswordAsync(long id, string password, long actingUserId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(password) || password.Length > 128)
            throw new ArgumentException("密码长度须为 1 到 128 个字符。");
        if (!await users.ChangePasswordAsync(id, password, actingUserId, cancellationToken)) return false;
        await tokens.RevokeAllAsync(id, actingUserId, cancellationToken);
        return true;
    }

    private static UserResponse? ToResponse(cn.felix.wowBot.Entity.User? user) => user is null
        ? null
        : new UserResponse(user.Id, user.Code, user.Name, user.IsSystemDefault, user.CreatedAtUtc);
}

public sealed class UserCodeAlreadyExistsException(Exception? innerException = null)
    : Exception("该账号已存在。", innerException);
