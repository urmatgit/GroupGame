using Microsoft.AspNetCore.Http;

namespace GroupGame.Application.Common;

/// <summary>
/// Expected (non-crash) application failure. The API maps <see cref="Code"/> to a stable error title
/// and <see cref="Status"/> to the HTTP status code of an RFC 7807 ProblemDetails response.
/// </summary>
public class AppException : Exception
{
    public string Code { get; }
    public int Status { get; }
    public IReadOnlyDictionary<string, string[]>? Errors { get; }

    public AppException(string code, string message, int status = StatusCodes.Status400BadRequest,
        IReadOnlyDictionary<string, string[]>? errors = null)
        : base(message)
    {
        Code = code;
        Status = status;
        Errors = errors;
    }
}

/// <summary>Stable error codes shared by the API and all clients.</summary>
public static class ErrorCodes
{
    public const string Validation = "VALIDATION_ERROR";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string Conflict = "CONFLICT";
    public const string AlreadyJoined = "ALREADY_JOINED";
    public const string SlotUnavailable = "SLOT_UNAVAILABLE";
    public const string GameNotJoinable = "GAME_NOT_JOINABLE";
    public const string Blacklisted = "BLACKLISTED";
    public const string CancellationDeadlinePassed = "CANCELLATION_DEADLINE_PASSED";
    public const string VenueTimeConflict = "VENUE_TIME_CONFLICT";
    public const string VenueInUse = "VENUE_IN_USE";
    public const string EntitlementRequired = "ENTITLEMENT_REQUIRED";
    public const string PaymentUnavailable = "PAYMENT_UNAVAILABLE";
    public const string AccountNotActive = "ACCOUNT_NOT_ACTIVE";
    public const string EmailNotConfirmed = "EMAIL_NOT_CONFIRMED";
    public const string ContactNotConfirmed = "CONTACT_NOT_CONFIRMED";
    public const string RateLimited = "RATE_LIMITED";
    public const string Internal = "INTERNAL";
}

public static class AppExceptions
{
    public static AppException NotFound(string message) =>
        new(ErrorCodes.NotFound, message, StatusCodes.Status404NotFound);

    public static AppException Forbidden(string message, string code = ErrorCodes.Forbidden) =>
        new(code, message, StatusCodes.Status403Forbidden);

    public static AppException Conflict(string message, string code = ErrorCodes.Conflict) =>
        new(code, message, StatusCodes.Status409Conflict);

    public static AppException Unprocessable(string message, string code = ErrorCodes.Conflict) =>
        new(code, message, StatusCodes.Status422UnprocessableEntity);

    public static AppException Validation(string message) =>
        new(ErrorCodes.Validation, message, StatusCodes.Status400BadRequest);

    public static AppException Unauthorized(string message = "Требуется авторизация.") =>
        new(ErrorCodes.Unauthorized, message, StatusCodes.Status401Unauthorized);

    public static AppException EntitlementRequired(string code) =>
        new(ErrorCodes.EntitlementRequired, $"Недостаточно прав: требуется {code}.", StatusCodes.Status403Forbidden);
}
