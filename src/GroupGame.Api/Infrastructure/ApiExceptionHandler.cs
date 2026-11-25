using System.Text.Json;
using GroupGame.Application.Common;
using GroupGame.Domain.Common;
using GroupGame.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GroupGame.Api.Infrastructure;

/// <summary>
/// Converts every expected failure into a stable RFC 7807 ProblemDetails payload
/// (<c>title</c> = machine-readable error code, <c>detail</c> = human-readable message).
/// </summary>
public sealed class ApiExceptionHandler : IExceptionHandler
{
    private readonly ILogger<ApiExceptionHandler> _logger;

    public ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, code, message, errors) = Map(exception);
        var language = UserLanguages.FromAcceptLanguage(httpContext.Request.Headers.AcceptLanguage.ToString());
        message = ErrorLocalization.Detail(code, language, message);

        if (status >= 500)
        {
            _logger.LogError(exception, "Unhandled API exception {TraceId}", httpContext.TraceIdentifier);
        }
        else
        {
            _logger.LogInformation("API business error {Code} ({Status}) {TraceId}", code, status,
                httpContext.TraceIdentifier);
        }

        httpContext.Response.StatusCode = status;
        httpContext.Response.ContentType = "application/problem+json";

        var payload = new Dictionary<string, object?>
        {
            ["type"] = $"https://httpstatuses.io/{status}",
            ["title"] = code,
            ["status"] = status,
            ["detail"] = message,
            ["traceId"] = httpContext.TraceIdentifier
        };

        if (errors is { Count: > 0 }) payload["errors"] = errors;

        await httpContext.Response.WriteAsync(JsonSerializer.Serialize(payload), cancellationToken);
        return true;
    }

    private static (int Status, string Code, string Message, IReadOnlyDictionary<string, string[]>? Errors) Map(
        Exception exception) => exception switch
    {
        AppException app => (app.Status, app.Code, app.Message, app.Errors),

        DomainException domain => (MapDomainStatus(domain.Code), domain.Code, domain.Message, null),

        FluentValidation.ValidationException validation => (400, ErrorCodes.Validation,
            "Проверьте корректность отправленных данных.", ToDictionary(validation)),

        UnauthorizedAccessException => (401, ErrorCodes.Unauthorized, "Требуется авторизация.", null),

        BadHttpRequestException bad => (bad.StatusCode, ErrorCodes.Validation, bad.Message, null),

        DbUpdateException { InnerException: PostgresException pg } => (MapPostgresStatus(pg),
            MapPostgresCode(pg), MapPostgresMessage(pg), null),

        JsonException => (400, ErrorCodes.Validation, "Некорректный JSON в теле запроса.", null),

        OperationCanceledException => (499, "REQUEST_CANCELLED", "Запрос отменён клиентом.", null),

        _ => (500, ErrorCodes.Internal, "Внутренняя ошибка сервера.", null)
    };

    private static IReadOnlyDictionary<string, string[]> ToDictionary(FluentValidation.ValidationException exception) =>
        exception.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

    private static int MapDomainStatus(string code) => code switch
    {
        "NOT_FOUND" => 404,
        "FORBIDDEN" => 403,
        "ALREADY_JOINED" or "SLOT_UNAVAILABLE" or "CONFLICT" => 409,
        "GAME_NOT_JOINABLE" or "CANCELLATION_DEADLINE_PASSED" or "BLACKLISTED" => 422,
        _ => 400
    };

    private static int MapPostgresStatus(PostgresException pg) => pg.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation => 409,
        PostgresErrorCodes.ForeignKeyViolation => 400,
        PostgresErrorCodes.ExclusionViolation => 409,
        _ => 500
    };

    private static string MapPostgresCode(PostgresException pg) => pg.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation => ErrorCodes.Conflict,
        PostgresErrorCodes.ForeignKeyViolation => ErrorCodes.Validation,
        _ => ErrorCodes.Internal
    };

    private static string MapPostgresMessage(PostgresException pg) => pg.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation => "Операция уже выполнена или конфликтует с существующими данными.",
        PostgresErrorCodes.ForeignKeyViolation => "Связанная запись не существует или уже удалена.",
        _ => "Ошибка базы данных."
    };
}

/// <summary>Readiness probe: verifies that PostgreSQL answers.</summary>
public sealed class PostgresHealthCheck : Microsoft.Extensions.Diagnostics.HealthChecks.IHealthCheck
{
    private readonly GroupGameDbContext _db;

    public PostgresHealthCheck(GroupGameDbContext db) => _db = db;

    public async Task<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult> CheckHealthAsync(
        Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await _db.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy("PostgreSQL доступен.")
                : Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy("PostgreSQL недоступен.");
        }
        catch (Exception exception)
        {
            return Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy(
                "PostgreSQL недоступен.", exception);
        }
    }
}
