namespace GroupGame.Application.Features.Blacklist;

/// <summary>Контракт личного чёрного списка организатора (docs/API.md §blacklist).</summary>
public sealed record BlacklistEntryDto(Guid Id, Guid BlockedUserId, string BlockedUserDisplayName,
    string? BlockedUserPhotoUrl, string? Reason, DateTimeOffset CreatedAt);

/// <summary>Строка журнала блокировок для админ-панели (ТЗ §18: «блокировки»).</summary>
public sealed record AdminBlacklistEntryDto(Guid Id, Guid? OwnerUserId, string OwnerName, string OwnerEmail,
    Guid BlockedUserId, string BlockedName, string BlockedEmail, string? Reason, DateTimeOffset CreatedAt);
