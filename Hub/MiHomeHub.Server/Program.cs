// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using MiHomeHub;
using MiHomeHub.Server;

if (args is ["--generate-key"])
{
    Console.WriteLine(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant());
    return 0;
}
if (args is ["--healthcheck"])
{
    try
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        var uri = Environment.GetEnvironmentVariable("HUB_HEALTH_URL") ?? "http://127.0.0.1:8080/healthz";
        using var result = await client.GetAsync(uri);
        return result.IsSuccessStatusCode ? 0 : 1;
    }
    catch { return 1; }
}

var keyPath = Environment.GetEnvironmentVariable("HUB_ACCESS_KEY_FILE");
var accessKey = string.IsNullOrWhiteSpace(keyPath)
    ? Environment.GetEnvironmentVariable("HUB_ACCESS_KEY")?.Trim() : File.ReadAllText(keyPath).Trim();
if (string.IsNullOrWhiteSpace(accessKey) || accessKey.Length is < 32 or > 256 ||
    accessKey.Any(c => c is < '!' or > '~'))
{
    Console.Error.WriteLine("请设置 HUB_ACCESS_KEY 或 HUB_ACCESS_KEY_FILE。用 --generate-key 生成一把新密钥。");
    return 2;
}
var auth = Encoding.UTF8.GetBytes("Bearer " + accessKey);
var directory = Path.GetFullPath(Environment.GetEnvironmentVariable("HUB_DATA_DIR") ??
    Path.Combine(AppContext.BaseDirectory, "data"));
Directory.CreateDirectory(directory);
using var instance = new FileStream(Path.Combine(directory, "instance.lock"), FileMode.OpenOrCreate,
    FileAccess.ReadWrite, FileShare.None);
using var protector = new ServerProtection(directory);
using var desktop = new DesktopSession(Path.Combine(directory, "desktop"), protector);
await desktop.Ready;
using var frames = new WebFrames(desktop);
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args, ContentRootPath = AppContext.BaseDirectory,
    WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
});
builder.WebHost.ConfigureKestrel(config =>
{
    config.AddServerHeader = false;
    config.Limits.MaxRequestBodySize = 16 * 1024;
    LanWeb.Configure(config, directory);
});
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
var app = builder.Build();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.CacheControl = "no-store";
    ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' blob:; style-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    if (ctx.Request.Path.StartsWithSegments("/api"))
    {
        var header = ctx.Request.Headers.Authorization.ToString();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(header), auth))
        {
            ctx.Response.StatusCode = 401;
            await ctx.Response.WriteAsJsonAsync(new { error = "请检查访问密钥" });
            return;
        }
    }
    await next(ctx);
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/healthz", () => desktop.Running ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503));
app.MapGet("/api/frame", frames.GetAsync);
app.MapPost("/api/input", async (DesktopInput input, CancellationToken ct) =>
{
    if (input.Kind is not ("down" or "move" or "up" or "key" or "text" or "wheel") ||
        input.Value?.Length > 4096 || Math.Abs(input.X) > 65536 || Math.Abs(input.Y) > 65536)
        return Results.BadRequest();
    return Results.Ok(new { typing = await desktop.SendAsync(input, ct) });
});
await app.RunAsync();
return 0;
