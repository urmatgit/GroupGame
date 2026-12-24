using GroupGame.Api.Infrastructure;
using GroupGame.Application.Features.Legal;

namespace GroupGame.Api.Endpoints.Legal;

/// <summary>Public legal documents (Пользовательское соглашение / Соглашение организатора).</summary>
public sealed class LegalEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapApiGroup("legal", "Legal");

        group.MapGet("/documents/{code}", (string code) =>
            {
                var normalized = LegalDocumentCatalog.NormalizeCode(code);
                if (normalized is null) return Results.NotFound();

                var path = Path.Combine(AppContext.BaseDirectory, "legal", $"{normalized}.md");
                if (!File.Exists(path)) return Results.NotFound();

                var content = File.ReadAllText(path);
                return Results.Ok(new LegalDocumentDto(
                    normalized,
                    LegalDocumentCatalog.TitleFor(normalized),
                    LegalDocumentCatalog.Version,
                    LegalDocumentCatalog.EffectiveDate,
                    content));
            })
            .AllowAnonymous()
            .WithName("GetLegalDocument")
            .WithSummary("Текст правового документа (?code=user-agreement|organizer-agreement)");
    }
}

public sealed record LegalDocumentDto(
    string Code,
    string Title,
    string Version,
    string EffectiveDate,
    string Content);
