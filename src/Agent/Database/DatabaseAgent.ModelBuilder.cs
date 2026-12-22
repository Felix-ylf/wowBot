using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using cn.felix.wowBot.Entity;

namespace cn.felix.wowBot.Agent.Database;

public static partial class DatabaseAgentModelBuilder
{
    public static ModelBuilder ApplyConfigurations(this ModelBuilder modelBuilder)
    {
        ConfigureAuctions(modelBuilder);
        ConfigureUser(modelBuilder.Entity<User>());
        ConfigureAuthSession(modelBuilder.Entity<AuthSession>());

        return modelBuilder;
    }

    private static void ConfigureUser(EntityTypeBuilder<User> builder)
    {
        ConfigureBase(builder, "t_User");

        builder.HasIndex(x => x.Code).IsUnique();

        builder.Property(x => x.Code).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Password).HasMaxLength(128).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(50).IsRequired();

        List<User> users = new List<User>();
        User user;

        user = new User();
        user.Initialization();
        user.Id = 1;
        user.IsSystemDefault = true;
        user.CreatedByUserId = 1;
        user.UpdatedByUserId = 1;
        user.Code = "admin";
        user.Password = "1111";
        user.Name = "管理员";
        users.Add(user);

        builder.HasData(users);
    }

    private static void ConfigureAuthSession(EntityTypeBuilder<AuthSession> builder)
    {
        ConfigureBase(builder, "t_AuthSession");

        builder.HasIndex(x => x.RefreshTokenHash).IsUnique();
        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.RefreshExpiresAtUtc);

        builder.Property(x => x.RefreshTokenHash).HasMaxLength(64).IsRequired();
    }

    private static void ConfigureBase<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TEntity>(EntityTypeBuilder<TEntity> builder, string tableName) where TEntity : Base
    {
        builder.ToTable(tableName);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CreatedByUserId).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedByUserId).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken();
    }
}
