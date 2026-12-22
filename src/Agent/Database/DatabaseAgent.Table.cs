using Microsoft.EntityFrameworkCore;
using cn.felix.wowBot.Entity;

namespace cn.felix.wowBot.Agent.Database;

public partial class DatabaseAgent
{
    public DbSet<User> TUser { get; set; }

    public DbSet<AuthSession> TAuthSession { get; set; }
}
