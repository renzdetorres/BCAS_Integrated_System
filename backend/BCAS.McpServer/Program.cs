using System.Security.Cryptography;
using System.Text;
using ModelContextProtocol.Server;
using BCAS.McpServer.Database;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<BcasDatabaseService>();

builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

var app = builder.Build();

// This server can read the school's database, so nothing is served without the access key.
// Set it with the environment variable Mcp__ApiKey (or "Mcp:ApiKey" in a settings file that is not committed).
// With no key configured every request is refused, so a missing setting can never leave the server open.
var accessKey = app.Configuration["Mcp:ApiKey"];

if (string.IsNullOrWhiteSpace(accessKey))
{
    app.Logger.LogError(
        "Mcp:ApiKey is not set. Every request will be refused until it is. " +
        "Set the environment variable Mcp__ApiKey.");
}

app.Use(async (context, next) =>
{
    if (string.IsNullOrWhiteSpace(accessKey))
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return;
    }

    if (!HasValidKey(context.Request, accessKey))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers.WWWAuthenticate = "Bearer";
        return;
    }

    await next();
});

app.MapMcp("/mcp");

app.Run();

// The key goes in the header "Authorization: Bearer <key>". Clients that can only be given a URL may
// use "?key=<key>" instead; that form can end up in server logs, so prefer the header.
static bool HasValidKey(HttpRequest request, string accessKey)
{
    string? supplied = null;

    var authorization = request.Headers.Authorization.ToString();

    if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
    {
        supplied = authorization["Bearer ".Length..].Trim();
    }
    else if (request.Query.TryGetValue("key", out var queryKey))
    {
        supplied = queryKey.ToString();
    }

    if (string.IsNullOrEmpty(supplied))
        return false;

    // Hash both sides so the comparison takes the same time whatever the length or content.
    var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(accessKey));
    var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));

    return CryptographicOperations.FixedTimeEquals(expectedHash, suppliedHash);
}
