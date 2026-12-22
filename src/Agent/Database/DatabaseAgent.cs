using Microsoft.EntityFrameworkCore;

namespace cn.felix.wowBot.Agent.Database;

public partial class DatabaseAgent : DbContext
{
    public DatabaseAgent(DbContextOptions options) : base(options)
    {

    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurations();
    }
}
