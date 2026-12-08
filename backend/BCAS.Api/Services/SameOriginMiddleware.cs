namespace BCAS.Api.Services;

/// <summary>
/// Refuses a request that changes something when a browser says it came from another site. The cookie is SameSite=Lax,
/// but on a shared hosting domain a neighbour's site can count as the "same site", so the Origin header is checked too.
/// Requests without an Origin (not sent by a web page) are left to the normal sign-in checks.
/// </summary>
public class SameOriginMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string[] _trusted;
    private readonly bool _isDevelopment;

    public SameOriginMiddleware(RequestDelegate next, IConfiguration configuration, IHostEnvironment environment)
    {
        _next = next;
        _isDevelopment = environment.IsDevelopment();
        _trusted = (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>())
            .Append(configuration["Frontend:BaseUrl"] ?? string.Empty)
            .ToArray();
    }

    public static bool IsAllowed(string origin, string requestHost, IEnumerable<string> trusted, bool isDevelopment)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var from)) return false;

        // The page and the API are served by the same host. The scheme is not compared: HTTPS may end at the host's proxy.
        if (string.Equals(from.Authority, requestHost, StringComparison.OrdinalIgnoreCase)) return true;
        if (isDevelopment && from.Host is "localhost" or "127.0.0.1") return true;

        return trusted.Any(t => Uri.TryCreate(t, UriKind.Absolute, out var other)
            && string.Equals(other.Authority, from.Authority, StringComparison.OrdinalIgnoreCase));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var origin = request.Headers.Origin.ToString();
        var readsOnly = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method);

        if (!readsOnly && origin.Length > 0 && !IsAllowed(origin, request.Host.Value ?? string.Empty, _trusted, _isDevelopment))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Title = "Request refused",
                Detail = "This request came from another website.",
                Status = StatusCodes.Status403Forbidden,
            });
            return;
        }

        await _next(context);
    }
}
