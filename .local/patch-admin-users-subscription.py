from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:60].replace("\n", " "))
            continue
        text = text.replace(old, new, 1)
        print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# 1. DTO: add subscription summary
patch("src/GroupGame.Application/Features/Admin/Users/AdminUserContracts.cs", [(
    """    DateTimeOffset? LastLoginAt,
    string? PlanCode);""",
    """    DateTimeOffset? LastLoginAt,
    string? PlanCode,
    AdminSubscriptionInfoDto? Subscription);""",
)])

# 2. Query: fetch subscriptions (plan + term) for page users
patch("src/GroupGame.Application/Features/Admin/Users/AdminUserQueries.cs", [(
    """        var plans = await _db.Subscriptions.AsNoTracking()
            .Where(subscription => ids.Contains(subscription.UserId)
                                   && subscription.Status == SubscriptionStatus.Active
                                   && subscription.CurrentPeriodEnd > now)
            .Select(subscription => new { subscription.UserId, subscription.Plan.Code })
            .ToListAsync(cancellationToken);

        var items = rows.Select(row => new AdminUserListItemDto(
                row.Id,
                row.Email,
                row.FirstName,
                row.LastName,
                AdminUserReader.BuildDisplayName(row.FirstName, row.LastName),
                row.Status,
                roles.Where(link => link.UserId == row.Id).Select(link => link.Name).OrderBy(name => name)
                    .ToList(),
                row.EmailConfirmedAt is not null,
                row.CreatedAt,
                row.LastLoginAt,
                plans.FirstOrDefault(plan => plan.UserId == row.Id)?.Code))
            .ToList();""",
    """        // Тариф и срок подписки для колонок «Подписка» / «Действует до».
        var subscriptionRows = await _db.Subscriptions.AsNoTracking()
            .Where(subscription => ids.Contains(subscription.UserId)
                                   && (subscription.Status == SubscriptionStatus.Active
                                       || subscription.Status == SubscriptionStatus.Suspended))
            .Select(subscription => new
            {
                subscription.UserId,
                subscription.Id,
                PlanCode = subscription.Plan.Code,
                PlanName = subscription.Plan.Name,
                subscription.Status,
                subscription.CurrentPeriodStart,
                subscription.CurrentPeriodEnd,
                subscription.AutoRenew,
                subscription.Provider
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(row =>
            {
                var selected = subscriptionRows
                    .Where(subscription => subscription.UserId == row.Id)
                    .OrderByDescending(subscription => subscription.Status == SubscriptionStatus.Active
                                                       && subscription.CurrentPeriodEnd > now)
                    .ThenByDescending(subscription => subscription.CurrentPeriodEnd)
                    .FirstOrDefault();
                var subscription = selected is null
                    ? null
                    : new AdminSubscriptionInfoDto(selected.Id, selected.PlanCode, selected.PlanName,
                        selected.Status, selected.CurrentPeriodStart, selected.CurrentPeriodEnd,
                        selected.AutoRenew, selected.Provider);

                return new AdminUserListItemDto(
                    row.Id,
                    row.Email,
                    row.FirstName,
                    row.LastName,
                    AdminUserReader.BuildDisplayName(row.FirstName, row.LastName),
                    row.Status,
                    roles.Where(link => link.UserId == row.Id).Select(link => link.Name).OrderBy(name => name)
                        .ToList(),
                    row.EmailConfirmedAt is not null,
                    row.CreatedAt,
                    row.LastLoginAt,
                    subscription?.PlanCode,
                    subscription);
            })
            .ToList();""",
)])
print("backend patched")
