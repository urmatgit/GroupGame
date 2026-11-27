using GroupGame.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Application.Abstractions;

/// <summary>
/// Persistence surface used by application handlers. Implemented by the EF Core DbContext in
/// Infrastructure; handlers never talk to Npgsql directly.
/// </summary>
public interface IAppDbContext
{
    DbSet<User> Users { get; }
    DbSet<Role> Roles { get; }
    DbSet<UserRole> UserRoles { get; }
    DbSet<UserSession> UserSessions { get; }
    DbSet<UserToken> UserTokens { get; }
    DbSet<City> Cities { get; }
    DbSet<Sport> Sports { get; }
    DbSet<SportLevel> SportLevels { get; }
    DbSet<Venue> Venues { get; }
    DbSet<UserSport> UserSports { get; }
    DbSet<Game> Games { get; }
    DbSet<GameParticipant> GameParticipants { get; }
    DbSet<GamePhoto> GamePhotos { get; }
    DbSet<GameParticipantHistory> GameParticipantHistory { get; }
    DbSet<GameAttendance> GameAttendances { get; }
    DbSet<GameHistory> GameHistory { get; }
    DbSet<GameTemplate> GameTemplates { get; }
    DbSet<Rating> Ratings { get; }
    DbSet<Review> Reviews { get; }
    DbSet<BlacklistEntry> BlacklistEntries { get; }
    DbSet<Complaint> Complaints { get; }
    DbSet<ModerationAction> ModerationActions { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<SubscriptionPlan> SubscriptionPlans { get; }
    DbSet<Entitlement> Entitlements { get; }
    DbSet<PlanEntitlement> PlanEntitlements { get; }
    DbSet<Subscription> Subscriptions { get; }
    DbSet<SubscriptionUsage> SubscriptionUsages { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<NotificationPreference> NotificationPreferences { get; }
    DbSet<SystemSetting> SystemSettings { get; }
    DbSet<PushDevice> PushDevices { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Unit of work with explicit transactions and PostgreSQL advisory locks for race-free joins.</summary>
public interface IUnitOfWork
{
    Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a transaction-scoped advisory lock for a game, serialising concurrent join/leave
    /// operations on the same game. Must be called inside an open transaction.
    /// </summary>
    Task AcquireGameLockAsync(Guid gameId, CancellationToken cancellationToken = default);

    /// <summary>Runs raw SQL (used for atomic counter updates and locking reads).</summary>
    Task<int> ExecuteSqlAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null,
        CancellationToken cancellationToken = default);
}

public interface ITransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);
    Task RollbackAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Composition module: every feature area registers its own services so Program.cs stays untouched.
/// Implementations are discovered by assembly scanning.
/// </summary>
public interface IDependencyModule
{
    void Register(IServiceCollection services, IConfiguration configuration);

    /// <summary>
    /// Same as <see cref="Register"/> plus the host environment name
    /// (Development / Test / Production). Modules that behave differently per mode override this
    /// overload; the default keeps backward compatibility.
    /// </summary>
    void Register(IServiceCollection services, IConfiguration configuration, string environmentName) =>
        Register(services, configuration);
}
