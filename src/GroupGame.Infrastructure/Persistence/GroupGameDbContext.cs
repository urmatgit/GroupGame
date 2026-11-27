using GroupGame.Application.Abstractions;
using GroupGame.Domain.Common;
using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Infrastructure.Persistence;

/// <summary>
/// Single EF Core context for PostgreSQL. Entity mapping lives in
/// <c>Persistence/Configurations/*Configuration.cs</c> and is discovered by scanning this assembly.
/// </summary>
public class GroupGameDbContext : DbContext, IAppDbContext
{
    public GroupGameDbContext(DbContextOptions<GroupGameDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<UserToken> UserTokens => Set<UserToken>();
    public DbSet<City> Cities => Set<City>();
    public DbSet<Sport> Sports => Set<Sport>();
    public DbSet<SportLevel> SportLevels => Set<SportLevel>();
    public DbSet<Venue> Venues => Set<Venue>();
    public DbSet<UserSport> UserSports => Set<UserSport>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<GameParticipant> GameParticipants => Set<GameParticipant>();
    public DbSet<GamePhoto> GamePhotos => Set<GamePhoto>();
    public DbSet<GameParticipantHistory> GameParticipantHistory => Set<GameParticipantHistory>();
    public DbSet<GameAttendance> GameAttendances => Set<GameAttendance>();
    public DbSet<GameHistory> GameHistory => Set<GameHistory>();
    public DbSet<GameTemplate> GameTemplates => Set<GameTemplate>();
    public DbSet<Rating> Ratings => Set<Rating>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<BlacklistEntry> BlacklistEntries => Set<BlacklistEntry>();
    public DbSet<Complaint> Complaints => Set<Complaint>();
    public DbSet<ModerationAction> ModerationActions => Set<ModerationAction>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<Entitlement> Entitlements => Set<Entitlement>();
    public DbSet<PlanEntitlement> PlanEntitlements => Set<PlanEntitlement>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionUsage> SubscriptionUsages => Set<SubscriptionUsage>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasPostgresExtension("pgcrypto");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(GroupGameDbContext).Assembly);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditTimestamps();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        ApplyAuditTimestamps();
        return base.SaveChanges();
    }

    private void ApplyAuditTimestamps()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.UpdatedAt = now;
                    break;
                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    entry.Property(e => e.CreatedAt).IsModified = false;
                    break;
            }
        }
    }
}
