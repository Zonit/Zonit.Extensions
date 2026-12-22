using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;
using Zonit.Extensions.Auth.Services;

namespace Microsoft.Extensions.DependencyInjection;

public static class ZonitAuthServiceCollectionExtensions
{
    /// <summary>
    /// Registers the framework-agnostic Auth core: the scoped
    /// <see cref="IAuthenticatedRepository"/> / <see cref="IAuthenticatedProvider"/> pair
    /// that carries the current <see cref="Zonit.Extensions.Identity"/> through a unit of work
    /// (request / circuit / job).
    /// </summary>
    /// <remarks>
    /// <para>This package has no opinion about how the identity is initialised. ASP.NET Core
    /// hosts get cookie-based hydration, scheme registration, authorization handlers,
    /// <c>[RequirePermission]</c> / <c>[RequireRole]</c>, and the Blazor
    /// <c>AuthenticationStateProvider</c> wiring from <c>Zonit.Extensions.Website</c> via
    /// <c>AddWebsite()</c>. Non-web hosts (console / mobile / WASM client) call this method
    /// and populate the repository directly through <see cref="IAuthenticatedRepository.Initialize"/>.</para>
    ///
    /// <para>Idempotent — every registration uses <c>TryAdd</c> so callers can layer their
    /// own implementations on top without worrying about ordering.</para>
    /// </remarks>
    public static IServiceCollection AddZonitAuth(this IServiceCollection services)
    {
        services.TryAddScoped<IAuthenticatedRepository, AuthenticatedRepository>();
        services.TryAddScoped<IAuthenticatedProvider, AuthenticatedService>();

        // Safety net: if the host never registers a real consumer-side adapter the
        // system still boots — every token resolves to Identity.Empty, every user
        // lookup returns null. Consumers register their EF/Dapper/remote-API impl via
        // services.AddScoped<IAuthSource, MyAuthSource>() and TryAdd skips this default.
        services.TryAddScoped<IAuthSource, NullAuthSource>();
        services.TryAddScoped<IUserDirectory, NullAuthSource>();

        // Invalidation hooks for the session-token cache. Nothing is cached without
        // Zonit.Extensions.Website, so the default is a no-op that AddWebsite() replaces —
        // an auth plug-in can call it unconditionally, from a web host or a worker.
        services.TryAddSingleton<IAuthSessionCache>(NullAuthSessionCache.Instance);

        // The user's settings. Stored nowhere until the auth plug-in registers its IUserSettingsSource.
        services.TryAddSingleton<IUserSettingsSource>(NullUserSettingsSource.Instance);
        services.TryAddScoped<UserSettingsService>();
        return services;
    }
}