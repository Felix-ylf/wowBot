namespace cn.felix.wowBot.Model.Users;

public sealed record CreateUserRequest(string Code, string Password, string Name);

public sealed record ChangeUserPasswordRequest(string Password);

public sealed record UserResponse(long Id, string Code, string Name, bool IsSystemDefault, DateTime CreatedAtUtc);
