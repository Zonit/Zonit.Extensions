using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Infrastructure;

/// <summary>
/// A real <see cref="WebApplication"/> running <c>AddWebsite</c> / <c>UseWebsite</c> on
/// <see cref="TestServer"/>, with one static asset (<c>/css/app.css</c>) mapped through
/// <c>MapStaticAssets</c> and a <see cref="CountingAuthSource"/> in place of the consumer's
/// data layer.
/// </summary>
internal sealed class WebsiteTestHost : IAsyncDisposable
{
    public const string AssetPath = "/css/app.css";
    public const string AssetBody = "body{color:#123456}";

    /// <summary>A fingerprinted JS initializer, the way an RCL's <c>*.lib.module.js</c> is published.</summary>
    public const string InitializerPath = "_content/Lib/Lib.fp0123abcd.lib.module.js";
    public const string InitializerLabel = "_content/Lib/Lib.lib.module.js";
    public const string InitializerBody = "export function afterWebStarted() { }";

    private readonly string _root;
    private readonly string _manifest;

    private WebsiteTestHost(WebApplication app, CountingAuthSource auth, string root, string manifest)
    {
        App = app;
        Auth = auth;
        _root = root;
        _manifest = manifest;
        Client = app.GetTestClient();
    }

    public WebApplication App { get; }

    public CountingAuthSource Auth { get; }

    public HttpClient Client { get; }

    public IServiceProvider Services => App.Services;

    public static async Task<WebsiteTestHost> StartAsync(
        Action<SiteOptions>? site = null,
        Action<IServiceCollection>? services = null,
        Action<WebsiteOptions>? website = null,
        IEnumerable<KeyValuePair<string, string?>>? configuration = null,
        string directory = "/",
        Action<WebApplication>? mountFirst = null)
    {
        // A unique application name per host: MapStaticAssets reads
        // "{ApplicationName}.staticwebassets.endpoints.json" from the output folder, and test
        // classes run in parallel.
        var name = "ZonitTests" + Guid.NewGuid().ToString("N");
        var root = Directory.CreateTempSubdirectory("zonit-tests-").FullName;
        var webRoot = Path.Combine(root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(webRoot, "css"));
        await File.WriteAllTextAsync(Path.Combine(webRoot, "css", "app.css"), AssetBody);
        Directory.CreateDirectory(Path.Combine(webRoot, "_content", "Lib"));
        await File.WriteAllTextAsync(Path.Combine(webRoot, InitializerPath), InitializerBody);

        var manifest = Path.Combine(AppContext.BaseDirectory, name + ".staticwebassets.endpoints.json");
        await File.WriteAllTextAsync(manifest, BuildManifest());

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = name,
            ContentRootPath = root,
            WebRootPath = webRoot,
            EnvironmentName = "Production",
        });
        builder.WebHost.UseTestServer();
        if (configuration is not null)
            builder.Configuration.AddInMemoryCollection(configuration);

        var auth = new CountingAuthSource();
        builder.Services.AddSingleton<IAuthSource>(auth);
        services?.Invoke(builder.Services);
        builder.Services.AddWebsite(website);

        var app = builder.Build();
        mountFirst?.Invoke(app);
        app.UseWebsite(directory, o =>
        {
            // TestServer speaks plain http; the redirect would turn every assertion into a 307.
            o.HttpsRedirection = false;
            o.ExceptionHandlerPath = null;
            o.Mode = WebsiteMode.Static;
            o.MapEndpoints(ep => ep.MapGet("/api/whoami", (HttpContext http) =>
                http.User.Identity?.IsAuthenticated == true ? http.User.Identity.Name ?? "?" : "anonymous"));
            site?.Invoke(o);
        });

        await app.StartAsync();
        return new WebsiteTestHost(app, auth, root, manifest);
    }

    /// <summary>A GET carrying the <c>Session</c> cookie.</summary>
    public Task<HttpResponseMessage> GetAsync(string path, string? sessionToken = null, Action<HttpRequestMessage>? configure = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (sessionToken is not null)
            request.Headers.Add("Cookie", $"{AuthExtensions.SessionCookieName}={sessionToken}");
        configure?.Invoke(request);
        return Client.SendAsync(request);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.StopAsync();
        await App.DisposeAsync();
        TryDelete(() => File.Delete(_manifest));
        TryDelete(() => Directory.Delete(_root, recursive: true));
    }

    private static void TryDelete(Action delete)
    {
        try { delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // The same shape the SDK writes for a Build manifest: one uncompressed CSS file and one
    // fingerprinted JS initializer carrying the label/fingerprint/integrity properties.
    private static string BuildManifest() => JsonSerializer.Serialize(new
    {
        Version = 1,
        ManifestType = "Build",
        Endpoints = new[]
        {
            Endpoint("css/app.css", "css/app.css", "text/css", AssetBody, []),
            Endpoint(InitializerPath, InitializerPath, "text/javascript", InitializerBody,
            [
                new { Name = "fingerprint", Value = "fp0123abcd" },
                new { Name = "integrity", Value = "sha256-zonit-tests" },
                new { Name = "label", Value = InitializerLabel },
                new { Name = "dependency-group", Value = "js-initializer" },
            ]),
        },
    });

    private static object Endpoint(string route, string file, string contentType, string body, object[] properties) => new
    {
        Route = route,
        AssetFile = file,
        Selectors = Array.Empty<object>(),
        ResponseHeaders = new[]
        {
            new { Name = "Content-Length", Value = body.Length.ToString() },
            new { Name = "Content-Type", Value = contentType },
            new { Name = "ETag", Value = "\"zonit-tests\"" },
            new { Name = "Last-Modified", Value = "Thu, 01 Jan 2026 00:00:00 GMT" },
        },
        EndpointProperties = properties,
    };
}
