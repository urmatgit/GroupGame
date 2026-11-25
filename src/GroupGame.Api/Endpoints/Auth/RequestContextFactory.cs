using GroupGame.Application.Features.Identity;

namespace GroupGame.Api.Endpoints.Auth;

internal static class RequestContextFactory
{
    /// <summary>Builds the (untrusted) device metadata stored on the session for the sessions screen.</summary>
    public static RequestContext ToRequestContext(this HttpContext context, string? deviceName = null)
    {
        var userAgent = context.Request.Headers.UserAgent.ToString();
        return new RequestContext(
            string.IsNullOrWhiteSpace(deviceName) ? null : deviceName.Trim(),
            context.Connection.RemoteIpAddress?.ToString(),
            string.IsNullOrWhiteSpace(userAgent) ? null : userAgent);
    }
}
