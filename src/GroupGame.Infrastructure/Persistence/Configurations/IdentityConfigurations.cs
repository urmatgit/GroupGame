using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroupGame.Infrastructure.Persistence.Configurations;

/// <summary>Users, roles and authentication-related tables.</summary>
public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToAuditableTable("Users");

        builder.Property(user => user.Email).RequiredText(320);
        builder.Property(user => user.NormalizedEmail).RequiredText(320);
        builder.Property(user => user.PasswordHash).RequiredText(512);
        builder.Property(user => user.FirstName).RequiredText(100);
        builder.Property(user => user.LastName).RequiredText(100);
        builder.Property(user => user.PhotoUrl).OptionalText(512);
        builder.Property(user => user.PhoneNumber).OptionalText(32);
        builder.Property(user => user.PreferredLanguage).RequiredText(8).HasDefaultValue("ru");
        builder.Property(user => user.Status).EnumAsString();
        builder.Property(user => user.Reliability).HasDefaultValue(100);

        builder.HasOne(user => user.City)
            .WithMany()
            .HasForeignKey(user => user.CityId)
            .OnDelete(DeleteBehavior.Restrict);

        // Sign-in lookups always use the normalised (upper-cased) e-mail: one account per address.
        builder.HasIndex(user => user.NormalizedEmail)
            .IsUnique()
            .HasDatabaseName("UX_Users_NormalizedEmail");
        builder.HasIndex(user => user.Email).HasDatabaseName("IX_Users_Email");
        builder.HasIndex(user => user.CityId).HasDatabaseName("IX_Users_CityId");
        builder.HasIndex(user => user.Status).HasDatabaseName("IX_Users_Status");
        builder.HasIndex(user => new { user.Status, user.LastLoginAt }).HasDatabaseName("IX_Users_Status_LastLoginAt");
    }
}

public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToEntityTable("Roles");

        builder.Property(role => role.Name).RequiredText(64);
        builder.Property(role => role.Description).OptionalText(256);

        builder.HasIndex(role => role.Name).IsUnique().HasDatabaseName("UX_Roles_Name");
    }
}

public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToEntityTable("UserRoles");

        builder.HasOne(userRole => userRole.User)
            .WithMany(user => user.Roles)
            .HasForeignKey(userRole => userRole.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(userRole => userRole.Role)
            .WithMany(role => role.Users)
            .HasForeignKey(userRole => userRole.RoleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(userRole => new { userRole.UserId, userRole.RoleId })
            .IsUnique()
            .HasDatabaseName("UX_UserRoles_UserId_RoleId");
        builder.HasIndex(userRole => userRole.RoleId).HasDatabaseName("IX_UserRoles_RoleId");
    }
}

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToEntityTable("UserSessions");

        builder.Property(session => session.RefreshTokenHash).RequiredText(128);
        builder.Property(session => session.RefreshTokenExpiresAt).IsRequired();
        builder.Property(session => session.CreatedAt).IsRequired();
        builder.Property(session => session.LastUsedAt).IsRequired();
        builder.Property(session => session.RevocationReason).OptionalText(256);
        builder.Property(session => session.DeviceName).OptionalText(256);
        builder.Property(session => session.IpAddress).OptionalText(64);
        builder.Property(session => session.UserAgent).OptionalText(512);

        builder.HasOne(session => session.User)
            .WithMany(user => user.Sessions)
            .HasForeignKey(session => session.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Rotation chains are linked for audit purposes only; a replaced session must not be deleted.
        builder.HasOne<UserSession>()
            .WithMany()
            .HasForeignKey(session => session.ReplacedBySessionId)
            .OnDelete(DeleteBehavior.Restrict);

        // A refresh token is globally unique and is looked up by its hash on every refresh call.
        builder.HasIndex(session => session.RefreshTokenHash)
            .IsUnique()
            .HasDatabaseName("UX_UserSessions_RefreshTokenHash");
        builder.HasIndex(session => new { session.UserId, session.RefreshTokenHash })
            .IsUnique()
            .HasDatabaseName("UX_UserSessions_UserId_RefreshTokenHash");
        builder.HasIndex(session => session.UserId).HasDatabaseName("IX_UserSessions_UserId");
        builder.HasIndex(session => new { session.UserId, session.RevokedAt })
            .HasDatabaseName("IX_UserSessions_UserId_RevokedAt");
    }
}

public sealed class UserTokenConfiguration : IEntityTypeConfiguration<UserToken>
{
    public void Configure(EntityTypeBuilder<UserToken> builder)
    {
        builder.ToEntityTable("UserTokens");

        builder.Property(token => token.Purpose).EnumAsString();
        builder.Property(token => token.TokenHash).RequiredText(128);
        builder.Property(token => token.ExpiresAt).IsRequired();
        builder.Property(token => token.CreatedAt).IsRequired();

        builder.HasOne(token => token.User)
            .WithMany()
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(token => token.TokenHash).IsUnique().HasDatabaseName("UX_UserTokens_TokenHash");
        builder.HasIndex(token => new { token.UserId, token.Purpose })
            .HasDatabaseName("IX_UserTokens_UserId_Purpose");
        builder.HasIndex(token => token.ExpiresAt).HasDatabaseName("IX_UserTokens_ExpiresAt");
    }
}
