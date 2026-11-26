using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Authentication;
using GroupGame.Infrastructure.Persistence;
using GroupGame.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroupGame.Infrastructure;

/// <summary>
/// Registers the shared infrastructure: PostgreSQL DbContext, unit of work, time, identity helpers,
/// JWT, settings, file storage and audit logging. Feature modules add their own services.
/// </summary>
public sealed class InfrastructureModule : IDependencyModule
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();

        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:Default is not configured. Set ConnectionStrings__Default or appsettings.");
        }

        services.AddDbContext<GroupGameDbContext>(options =>
        {
            // No EnableRetryOnFailure: the retrying execution strategy is incompatible with the
            // user-initiated transactions used by join/leave/promotion. Concurrency is handled by
            // PostgreSQL advisory locks + unique indexes instead (docs/ARCHITECTURE.md §3.1).
            options.UseNpgsql(connectionString, npgsql => npgsql.CommandTimeout(60));
            options.EnableSensitiveDataLogging(false);
        });

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<GroupGameDbContext>());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<ISystemSettings, SystemSettings>();
        services.AddScoped<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IPasswordHasherService, PasswordHasherService>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        SeedDefaults(services, configuration);
    }

    /// <summary>Seeds platform settings/mail defaults on startup so handlers never see empty settings.</summary>
    private static void SeedDefaults(IServiceCollection services, IConfiguration configuration)
    {
        services.AddHostedService<PlatformSettingsBootstrapper>();
    }
}

/// <summary>Ensures the key/value settings and entitlement catalogue exist (idempotent).</summary>
public sealed class PlatformSettingsBootstrapper : Microsoft.Extensions.Hosting.IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PlatformSettingsBootstrapper(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GroupGameDbContext>();

        try
        {
            if (!await db.SystemSettings.AnyAsync(cancellationToken))
            {
                var defaults = new (string Key, string Value, SystemSettingValueType Type, string Description)[]
                {
                    (SystemSettingKeys.DefaultCancellationDeadlineHours, "3", SystemSettingValueType.Integer, "Срок самостоятельной отмены участия, часы"),
                    (SystemSettingKeys.RatingWindowHours, "48", SystemSettingValueType.Integer, "Окно скрытия оценок до раскрытия, часы"),
                    (SystemSettingKeys.DefaultMaxPlayers, "12", SystemSettingValueType.Integer, "Максимум игроков по умолчанию"),
                    (SystemSettingKeys.NoShowLimitPerMonth, "3", SystemSettingValueType.Integer, "Порог неявок в месяц"),
                    (SystemSettingKeys.TemplateHorizonDays, "60", SystemSettingValueType.Integer, "Горизонт генерации шаблонов, дни"),
                    (SystemSettingKeys.ReminderHours, "24,12,3", SystemSettingValueType.String, "Часы напоминаний"),
                    (SystemSettingKeys.PushEnabled, "true", SystemSettingValueType.Boolean, "Включить push-уведомления"),
                    (SystemSettingKeys.SupportEmail, "support@groupgame.local", SystemSettingValueType.String, "Почта поддержки"),
                    (SystemSettingKeys.DefaultCurrency, "RUB", SystemSettingValueType.String, "Валюта по умолчанию"),
                    (SystemSettingKeys.DefaultTimeZone, "Europe/Moscow", SystemSettingValueType.String, "Часовой пояс по умолчанию")
                };

                foreach (var item in defaults)
                {
                    db.SystemSettings.Add(new Domain.Entities.SystemSetting
                    {
                        Key = item.Key,
                        Value = item.Value,
                        ValueType = item.Type,
                        Description = item.Description
                    });
                }

                await db.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception)
        {
            // The database may not be migrated yet (design-time tooling). Startup must not crash.
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
