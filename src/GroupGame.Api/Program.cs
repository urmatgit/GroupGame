using System.Net;
using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Api.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Hosting;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}"));

builder.Services.AddGroupGameApi(builder.Configuration, builder.Environment);

// Behind nginx all requests arrive from loopback. Trust only the local reverse proxy so that
// rate limiting, session auditing and admin diagnostics see the real client IP and scheme.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownProxies.Add(IPAddress.Loopback);
    options.KnownProxies.Add(IPAddress.IPv6Loopback);
});

var app = builder.Build();

// Must run before HTTPS redirection, CORS, rate limiting and authentication.
app.UseForwardedHeaders();

// Serilog снаружи ExceptionHandler: в лог попадает итоговый статус ответа (например, 404 из ProblemDetails),
// а не 500 от исключения, которое затем преобразовал обработчик ошибок.
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
    {
        diagnosticContext.Set("TraceId", httpContext.TraceIdentifier);
    };
});
app.UseExceptionHandler();

app.UseStatusCodePages();

// Защитные заголовки для всех ответов (находка аудита безопасности: nosniff особенно важен
// для раздаваемых через UseStaticFiles загрузок, чтобы браузер не исполнял HTML/SVG).
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

// Платформа работает только по HTTPS: небезопасные запросы перенаправляются, браузерам отдаётся HSTS.
// В интеграционных тестах (TestServer, plain http) принудительный HTTPS отключается через Https:Enforce=false.
if (app.Configuration.GetValue("Https:Enforce", true))
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseCors(ServiceRegistration.CorsPolicy);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

var exposeApiDocs = app.Environment.IsDevelopment() ||
                    app.Environment.IsEnvironment("Test");
if (exposeApiDocs)
{
    // В Test документация доступна под /api/, чтобы её проксировал существующий nginx.
    app.MapOpenApi("/api/openapi/{documentName}.json");
    app.MapScalarApiReference("/api/scalar",
        options => options.WithOpenApiRoutePattern("/api/openapi/{documentName}.json"));
}

app.UseStaticFiles();

app.MapGet("/", (IHostEnvironment env) =>
    env.IsDevelopment() ? Results.Redirect("/api/scalar") : Results.Ok(new { service = "Group Game API", status = "ok" }));
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready");

app.MapEndpointGroups(typeof(Program).Assembly);

await DatabaseInitializer.InitializeAsync(app.Services, app.Configuration, app.Logger, app.Environment);

app.Run();

/// <summary>Entry point marker for WebApplicationFactory-based integration tests.</summary>
public partial class Program
{
}
