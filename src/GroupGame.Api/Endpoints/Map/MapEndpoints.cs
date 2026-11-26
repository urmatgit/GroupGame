using GroupGame.Api.Infrastructure;
using GroupGame.Application.Features.Map;

namespace GroupGame.Api.Endpoints.Map;

/// <summary>
/// Серверный прокси тайлов карты (OpenStreetMap). Клиенты запрашивают PNG у нашего API,
/// поэтому им не нужен прямой доступ в интернет; ответы кэшируются в памяти и на диске.
/// </summary>
public sealed class MapTileEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        // Тайлы грузятся тегом <img> (без Authorization), поэтому endpoint анонимный;
        // злоупотребления ограничены rate-limiter-политикой API и кэшем.
        var map = app.MapApiGroup("map", "Карта");

        map.MapGet("/tiles/{z:int}/{x:int}/{y:int}", async (int z, int x, int y, MapTileService tiles,
                HttpContext httpContext, CancellationToken cancellationToken) =>
            {
                var bytes = await tiles.GetTileAsync(z, x, y, cancellationToken);
                if (bytes is null) return Results.NotFound();

                // Тайлы OSM меняются редко: агрессивное кэширование и на клиенте, и в браузере.
                httpContext.Response.Headers.CacheControl = "public,max-age=604800";
                return Results.File(bytes, "image/png");
            })
            .WithName("MapTile");
    }
}
