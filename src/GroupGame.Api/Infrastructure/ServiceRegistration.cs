using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GroupGame.Application.Abstractions;
using GroupGame.Infrastructure.Authentication;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

namespace GroupGame.Api.Infrastructure;

public static class ServiceRegistration
{
    public const string PolicyRequireUser = "RequireUser";
    public const string PolicyRequireModerator = "RequireModerator";
    public const string PolicyRequireAdministrator = "RequireAdministrator";
    public const string RateLimitAuth = "auth";
    public const string RateLimitApi = "api";
    public const string RateLimitUpload = "upload";
    public const string CorsPolicy = "GroupGameClients";

    private static readonly Assembly[] ModuleAssemblies =
    {
        typeof(Program).Assembly,
        typeof(GroupGame.Application.Abstractions.IDependencyModule).Assembly,
        typeof(GroupGame.Infrastructure.InfrastructureModule).Assembly
    };

    public static IServiceCollection AddGroupGameApi(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment environment)
    {
        // Multipart form bodies must stay in memory: the restricted token cannot write ASP.NET temp files.
        services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
        {
            options.MemoryBufferThreshold = 16 * 1024 * 1024;
            options.MultipartBodyLengthLimit = 20 * 1024 * 1024;
            options.ValueLengthLimit = 4 * 1024 * 1024;
        });
        services.AddEndpointsApiExplorer();
        services.AddHttpContextAccessor();
        services.AddProblemDetails();
        services.AddExceptionHandler<ApiExceptionHandler>();

        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            // Enums are serialized with their exact domain names ("Open", "Active", "InProgress"):
            // that is the contract documented in docs/API.md and consumed by both clients.
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

        RegisterModules(services, configuration, environment.EnvironmentName);
        AddAuthenticationAndAuthorization(services, configuration, environment);
        // HTTPS-only: порт задаётся конфигурацией (Https:Port), по умолчанию 5443.
        services.AddHttpsRedirection(options =>
        {
            options.HttpsPort = configuration.GetValue("Https:Port", 5443);
        });

        AddRateLimiting(services, configuration);
        AddCors(services, configuration, environment);
        AddOpenApi(services);
        AddHealthChecks(services);

        return services;
    }

    /// <summary>Runs every <see cref="IDependencyModule"/> found in the application assemblies.</summary>
    private static void RegisterModules(IServiceCollection services, IConfiguration configuration,
        string environmentName)
    {
        var moduleType = typeof(IDependencyModule);
        var modules = ModuleAssemblies
            .Distinct()
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false } && moduleType.IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .Select(t => (IDependencyModule)Activator.CreateInstance(t)!)
            .ToList();

        foreach (var module in modules)
        {
            module.Register(services, configuration, environmentName);
        }
    }

    private static void AddAuthenticationAndAuthorization(IServiceCollection services,
        IConfiguration configuration, IHostEnvironment environment)
    {
        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        if (string.IsNullOrWhiteSpace(jwt.SigningKey) || jwt.SigningKey.Length < 32)
        {
            if (environment.IsDevelopment())
            {
                // Development fallback keeps the API runnable before secrets are configured.
                jwt.SigningKey = "development-only-signing-key-change-me-0123456789";
            }
            else
            {
                throw new InvalidOperationException(
                    "Jwt:SigningKey обязателен (минимум 32 символа) во всех окружениях, кроме Development.");
            }
        }

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = true;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        System.Text.Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    RoleClaimType = System.Security.Claims.ClaimTypes.Role,
                    NameClaimType = System.Security.Claims.ClaimTypes.Email
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var db = context.HttpContext.RequestServices
                            .GetRequiredService<GroupGame.Application.Abstractions.IAppDbContext>();
                        var userIdValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                        var sessionValue = context.Principal?.FindFirstValue("sid");

                        if (!Guid.TryParse(userIdValue, out var userId) ||
                            !Guid.TryParse(sessionValue, out var sessionId))
                        {
                            context.Fail("Access token is not bound to a valid session.");
                            return;
                        }

                        var now = DateTimeOffset.UtcNow;
                        var sessionActive = await db.UserSessions.AsNoTracking().AnyAsync(
                            session => session.Id == sessionId
                                       && session.UserId == userId
                                       && session.RevokedAt == null
                                       && session.RefreshTokenExpiresAt > now,
                            context.HttpContext.RequestAborted);

                        // Account status is additionally enforced by handlers (403 ACCOUNT_NOT_ACTIVE);
                        // admin blocking/deletion already revokes all sessions, so old access tokens die above.
                        if (!sessionActive)
                        {
                            context.Fail("Session revoked.");
                        }
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(PolicyRequireUser, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(PolicyRequireModerator, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(SystemRoles.Moderator, SystemRoles.Administrator))
            .AddPolicy(PolicyRequireAdministrator, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(SystemRoles.Administrator));
    }

    private static void AddRateLimiting(IServiceCollection services, IConfiguration configuration)
    {
        // Integration tests (WebApplicationFactory) share a single "unknown" partition because
        // TestServer has no remote IP, so they disable throttling through configuration.
        var enabled = configuration.GetValue("RateLimiting:Enabled", true);
        var authPermit = enabled ? 20 : int.MaxValue;
        var apiPermit = enabled ? 300 : int.MaxValue;

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(RateLimitAuth, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = authPermit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));

            options.AddPolicy(RateLimitApi, context =>
                RateLimitPartition.GetSlidingWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = apiPermit,
                        Window = TimeSpan.FromMinutes(1),
                        SegmentsPerWindow = 6,
                        QueueLimit = 0
                    }));

            var uploadPermit = enabled ? 30 : int.MaxValue;
            options.AddPolicy(RateLimitUpload, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = uploadPermit,
                        Window = TimeSpan.FromHours(1),
                        QueueLimit = 0
                    }));
        });
    }

    private static void AddCors(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var allowed = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                      ?? Array.Empty<string>();

        services.AddCors(options => options.AddPolicy(CorsPolicy, policy =>
        {
            if (allowed.Length > 0)
            {
                policy.WithOrigins(allowed);
            }
            else
            {
                policy.SetIsOriginAllowed(_ => environment.IsDevelopment());
            }

            policy.AllowAnyHeader().AllowAnyMethod();
        }));
    }

    private static void AddOpenApi(IServiceCollection services)
    {
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = "Group Game API",
                    Version = "v1",
                    Description = "REST API платформы групповых спортивных игр (волейбол, футбол, баскетбол и др.)."
                };

                return Task.CompletedTask;
            });
        });
    }

    private static void AddHealthChecks(IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres", tags: new[] { "ready" });
    }
}
