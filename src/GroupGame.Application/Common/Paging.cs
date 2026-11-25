namespace GroupGame.Application.Common;

/// <summary>Pagination input, clamped to a safe range (pageSize 1..100).</summary>
public sealed record PageQuery
{
    public const int MaxPageSize = 100;
    public const int DefaultPageSize = 20;

    private readonly int _page = 1;
    private readonly int _pageSize = DefaultPageSize;

    public int Page
    {
        get => _page;
        init => _page = value < 1 ? 1 : value;
    }

    public int PageSize
    {
        get => _pageSize;
        init => _pageSize = value < 1 ? DefaultPageSize : value > MaxPageSize ? MaxPageSize : value;
    }

    public int Skip => (Page - 1) * PageSize;

    public static PageQuery Of(int? page, int? pageSize) => new()
    {
        Page = page ?? 1,
        PageSize = pageSize ?? DefaultPageSize
    };
}

/// <summary>Standard paged envelope used by every list endpoint.</summary>
public sealed record PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = PageQuery.DefaultPageSize;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public static PagedResult<T> Empty(PageQuery query) => new()
    {
        Items = Array.Empty<T>(),
        Page = query.Page,
        PageSize = query.PageSize,
        TotalCount = 0
    };

    public static PagedResult<T> Create(IReadOnlyList<T> items, int totalCount, PageQuery query) => new()
    {
        Items = items,
        Page = query.Page,
        PageSize = query.PageSize,
        TotalCount = totalCount
    };
}
