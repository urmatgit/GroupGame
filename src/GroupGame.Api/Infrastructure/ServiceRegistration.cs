using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GroupGame.Application.Abstractions;
using GroupGame.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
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

        RegisterModules(services, configuration);
        AddAuthenticationAndAuthorization(services, configuration);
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
    private static void RegisterModules(IServiceCollection services, IConfiguration configuration)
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
            module.Register(services, configuration);
        }
    }

    private static void AddAuthenticationAndAuthorization(IServiceCollection services, IConfiguration configuration)
    {
        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        if (string.IsNullOrWhiteSpace(jwt.SigningKey) || jwt.SigningKey.Length < 32)
        {
            // Development fallback keeps the API runnable before secrets are configured.
            jwt.SigningKey = "development-only-signing-key-change-me-0123456789";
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
                    OnMessageReceived = context =>
                    {
                        // SignalR-style query token support is handy for the admin panel preview.
                        var accessToken = context.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(accessToken) &&
                            context.HttpContext.Request.Path.StartsWithSegments("/api"))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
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
