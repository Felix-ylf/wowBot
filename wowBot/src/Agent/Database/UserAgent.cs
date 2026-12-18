using Microsoft.EntityFrameworkCore;
using cn.felix.wowBot.Entity;

namespace cn.felix.wowBot.Agent.Database;

/// <summary>Database operations for user accounts. Passwords are intentionally stored as supplied.</summary>
public sealed class UserAgent(DatabaseAgent database)
{
    public Task<User?> FindByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        database.TUser.AsNoTracking().SingleOrDefaultAsync(user => user.Code == code, cancellationToken);

    public Task<User?> FindByIdAsync(long id, CancellationToken cancellationToken = default) =>
        database.TUser.AsNoTracking().SingleOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task<List<User>> ListAsync(CancellationToken cancellationToken = default) =>
        database.TUser.AsNoTracking().OrderBy(user => user.Id).ToListAsync(cancellationToken);

    public async Task<User> CreateAsync(string code, string password, string name, long createdByUserId, CancellationToken cancellationToken = default)
    {
        var user = new User
        {
            Code = code,
            Password = password,
            Name = name,
            CreatedByUserId = createdByUserId,
            UpdatedByUserId = createdByUserId
        };
        user.Initialization();
        await database.TUser.AddAsync(user, cancellationToken);
        await database.SaveChangesAsync(cancellationToken);
        return user;
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var user = await database.TUser.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (user is null) return false;
        database.TUser.Remove(user);
        await database.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> ChangePasswordAsync(long id, string password, long updatedByUserId, CancellationToken cancellationToken = default)
    {
        var user = await database.TUser.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (user is null) return false;
        user.Password = password;
        user.UpdatedByUserId = updatedByUserId;
        user.UpdatedAtUtc = DateTime.UtcNow;
        user.Version = Guid.NewGuid();
        await database.SaveChangesAsync(cancellationToken);
        return true;
    }
}
