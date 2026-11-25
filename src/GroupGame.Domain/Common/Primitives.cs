namespace GroupGame.Domain.Common;

/// <summary>Base type for every persisted entity: a UUID primary key.</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
}

/// <summary>Entity with UTC audit timestamps maintained by the persistence layer.</summary>
public abstract class AuditableEntity : Entity
{
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Business rule violation. Translated to 4xx ProblemDetails by the API layer.</summary>
public class DomainException : Exception
{
    public string Code { get; }

    public DomainException(string code, string message) : base(message)
    {
        Code = code;
    }

    public static DomainException NotFound(string what) => new("NOT_FOUND", $"{what} не найден(а).");
    public static DomainException Conflict(string code, string message) => new(code, message);
    public static DomainException Forbidden(string code, string message) => new(code, message);
    public static DomainException Invalid(string message) => new("VALIDATION_ERROR", message);
}
