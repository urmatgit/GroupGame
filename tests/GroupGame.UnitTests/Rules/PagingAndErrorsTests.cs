using GroupGame.Application.Common;
using GroupGame.Domain.Common;
using Xunit;

namespace GroupGame.UnitTests.Rules;

/// <summary>
/// Contract primitives shared by every endpoint: pagination clamping/envelope and the RFC 7807
/// error mapping surface (AppException/ErrorCodes/DomainException).
/// </summary>
public sealed class PagingAndErrorsTests
{
    // ---------- PageQuery ----------

    [Fact]
    public void PageQuery_DefaultsToFirstPageOfTwenty()
    {
        var query = new PageQuery();

        Assert.Equal(1, query.Page);
        Assert.Equal(20, query.PageSize);
        Assert.Equal(0, query.Skip);
    }

    [Fact]
    public void PageQuery_Of_NullValues_UsesDefaults()
    {
        var query = PageQuery.Of(null, null);

        Assert.Equal(1, query.Page);
        Assert.Equal(PageQuery.DefaultPageSize, query.PageSize);
    }

    [Fact]
    public void PageQuery_Of_KeepsValidValues()
    {
        var query = PageQuery.Of(3, 50);

        Assert.Equal(3, query.Page);
        Assert.Equal(50, query.PageSize);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void PageQuery_PageBelowOne_IsClampedToOne(int page)
    {
        Assert.Equal(1, new PageQuery { Page = page }.Page);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void PageQuery_NonPositivePageSize_FallsBackToDefault(int pageSize)
    {
        Assert.Equal(PageQuery.DefaultPageSize, new PageQuery { PageSize = pageSize }.PageSize);
    }

    [Fact]
    public void PageQuery_PageSizeAboveMaximum_IsClampedToMax()
    {
        var query = new PageQuery { PageSize = 1000 };

        Assert.Equal(PageQuery.MaxPageSize, query.PageSize);
        Assert.Equal(100, query.PageSize);
    }

    [Fact]
    public void PageQuery_PageSizeAtMaximum_IsKept()
    {
        Assert.Equal(100, new PageQuery { PageSize = 100 }.PageSize);
    }

    [Theory]
    [InlineData(1, 20, 0)]
    [InlineData(2, 20, 20)]
    [InlineData(3, 10, 20)]
    [InlineData(5, 100, 400)]
    public void PageQuery_Skip_IsPageMinusOneTimesPageSize(int page, int pageSize, int expectedSkip)
    {
        var query = new PageQuery { Page = page, PageSize = pageSize };

        Assert.Equal(expectedSkip, query.Skip);
    }

    // ---------- PagedResult ----------

    [Fact]
    public void PagedResult_Empty_CarriesRequestedPageAndZeroTotal()
    {
        var result = PagedResult<string>.Empty(new PageQuery { Page = 2, PageSize = 10 });

        Assert.Empty(result.Items);
        Assert.Equal(2, result.Page);
        Assert.Equal(10, result.PageSize);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(0, result.TotalPages);
    }

    [Fact]
    public void PagedResult_Create_KeepsItemsAndComputesTotalPages()
    {
        var items = new[] { "a", "b" };

        var result = PagedResult<string>.Create(items, totalCount: 42, new PageQuery { Page = 1, PageSize = 20 });

        Assert.Equal(items, result.Items);
        Assert.Equal(42, result.TotalCount);
        Assert.Equal(3, result.TotalPages); // ceil(42 / 20)
    }

    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(1, 20, 1)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    [InlineData(40, 20, 2)]
    [InlineData(101, 100, 2)]
    public void PagedResult_TotalPages_IsCeilingDivision(int totalCount, int pageSize, int expected)
    {
        var result = new PagedResult<string> { TotalCount = totalCount, PageSize = pageSize };

        Assert.Equal(expected, result.TotalPages);
    }

    [Fact]
    public void PagedResult_DefaultItems_AreEmpty()
    {
        Assert.Empty(new PagedResult<int>().Items);
    }

    // ---------- AppException / ErrorCodes ----------

    [Fact]
    public void AppException_DefaultsToBadRequestWithoutFieldErrors()
    {
        var exception = new AppException(ErrorCodes.Conflict, "Конфликт");

        Assert.Equal(ErrorCodes.Conflict, exception.Code);
        Assert.Equal("Конфликт", exception.Message);
        Assert.Equal(400, exception.Status);
        Assert.Null(exception.Errors);
    }

    [Fact]
    public void AppException_KeepsStatusAndFieldErrors()
    {
        var errors = new Dictionary<string, string[]> { ["email"] = new[] { "Уже занят" } };

        var exception = new AppException(ErrorCodes.Validation, "Ошибка", 422, errors);

        Assert.Equal(422, exception.Status);
        Assert.Same(errors, exception.Errors);
    }

    [Fact]
    public void AppExceptions_NotFound_MapsTo404()
    {
        var exception = AppExceptions.NotFound("Игра не найдена");

        Assert.Equal(ErrorCodes.NotFound, exception.Code);
        Assert.Equal(404, exception.Status);
    }

    [Fact]
    public void AppExceptions_Forbidden_MapsTo403WithDefaultCode()
    {
        var exception = AppExceptions.Forbidden("Нет доступа");

        Assert.Equal(ErrorCodes.Forbidden, exception.Code);
        Assert.Equal(403, exception.Status);
    }

    [Fact]
    public void AppExceptions_Forbidden_KeepsCustomCode()
    {
        var exception = AppExceptions.Forbidden("Вы в чёрном списке", ErrorCodes.Blacklisted);

        Assert.Equal(ErrorCodes.Blacklisted, exception.Code);
        Assert.Equal(403, exception.Status);
    }

    [Fact]
    public void AppExceptions_Conflict_MapsTo409()
    {
        var exception = AppExceptions.Conflict("Место занято", ErrorCodes.SlotUnavailable);

        Assert.Equal(409, exception.Status);
        Assert.Equal(ErrorCodes.SlotUnavailable, exception.Code);
    }

    [Fact]
    public void AppExceptions_Unprocessable_MapsTo422()
    {
        var exception = AppExceptions.Unprocessable("Игра отменена", ErrorCodes.GameNotJoinable);

        Assert.Equal(422, exception.Status);
        Assert.Equal(ErrorCodes.GameNotJoinable, exception.Code);
    }

    [Fact]
    public void AppExceptions_Validation_MapsTo400()
    {
        var exception = AppExceptions.Validation("Некорректные данные");

        Assert.Equal(400, exception.Status);
        Assert.Equal(ErrorCodes.Validation, exception.Code);
    }

    [Fact]
    public void AppExceptions_Unauthorized_MapsTo401()
    {
        var exception = AppExceptions.Unauthorized();

        Assert.Equal(401, exception.Status);
        Assert.Equal(ErrorCodes.Unauthorized, exception.Code);
    }

    [Fact]
    public void AppExceptions_EntitlementRequired_Is403AndMentionsTheRight()
    {
        var exception = AppExceptions.EntitlementRequired("CREATE_GAME");

        Assert.Equal(403, exception.Status);
        Assert.Equal(ErrorCodes.EntitlementRequired, exception.Code);
        Assert.Contains("CREATE_GAME", exception.Message);
    }

    [Fact]
    public void ErrorCodes_AreUniqueAndUpperSnakeCase()
    {
        var codes = typeof(ErrorCodes)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToArray();

        Assert.NotEmpty(codes);
        Assert.Equal(codes.Length, codes.Distinct(StringComparer.Ordinal).Count());
        Assert.All(codes, code => Assert.Matches("^[A-Z][A-Z0-9_]*$", code));
    }

    // ---------- DomainException ----------

    [Fact]
    public void DomainException_NotFound_SetsCodeAndMessage()
    {
        var exception = DomainException.NotFound("Игра");

        Assert.Equal("NOT_FOUND", exception.Code);
        Assert.Contains("Игра", exception.Message);
    }

    [Fact]
    public void DomainException_Factories_SetExpectedCodes()
    {
        Assert.Equal("ALREADY_JOINED", DomainException.Conflict("ALREADY_JOINED", "Уже записан").Code);
        Assert.Equal("BLACKLISTED", DomainException.Forbidden("BLACKLISTED", "Заблокирован").Code);
        Assert.Equal("VALIDATION_ERROR", DomainException.Invalid("Некорректно").Code);
    }
}
