using System.Net;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.SystemApi;

/// <summary>Public legal documents served to registration and Premium checkout screens.</summary>
[Collection(TestDatabase.Collection)]
public sealed class LegalDocumentsTests : ApiTestBase
{
    public LegalDocumentsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Theory]
    [InlineData("user-agreement", "Пользовательское соглашение")]
    [InlineData("organizer-agreement", "Соглашение организатора")]
    public async Task Document_IsPublicAndPublished(string code, string expectedTitle)
    {
        var document = await SendAndReadAsync(HttpMethod.Get, $"/api/legal/documents/{code}");

        Assert.Equal(code, document.Text("code"));
        Assert.Contains(expectedTitle, document.Text("title"));
        Assert.Equal("1.0", document.Text("version"));
        Assert.Equal("2026-12-24", document.Text("effectiveDate"));
        Assert.Contains(expectedTitle, document.Text("content"));
        Assert.Contains("Group Game", document.Text("content"));
    }

    [Fact]
    public async Task UnknownDocument_ReturnsNotFound()
    {
        using var response = await GetAsync("/api/legal/documents/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
