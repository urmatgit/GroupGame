using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Api.Seed;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}"));

builder.Services.AddGroupGameApi(builder.Configuration, builder.Environment);

var app = builder.Build();

app.UseExceptionHandler();
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
    {
        diagnosticContext.Set("TraceId", httpContext.TraceIdentifier);
    };
});

app.UseStatusCodePages();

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

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference("/scalar");
}

app.UseStaticFiles();

app.MapGet("/", () => Results.Redirect("/scalar"));
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready");

app.MapEndpointGroups(typeof(Program).Assembly);

await DatabaseInitializer.InitializeAsync(app.Services, app.Configuration, app.Logger);

app.Run();

/// <summary>Entry point marker for WebApplicationFactory-based integration tests.</summary>
public partial class Program
{
}
