using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Website.Authentication;

namespace Zonit.Extensions.Website;

/// <summary>Service registrations behind the session token cache.</summary>
internal static class SessionAuthenticationSetup
{
    public static void AddSessionAuthentication(IServiceCollection services)
    {
        services.AddOptions<SessionAuthenticationOptions>();

        // Bound from "Auth:Session" at resolve time and re-bound on reload, without making
        // IConfiguration a hard requirement — the same tolerant pattern as the Culture options.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IConfigureOptions<SessionAuthenticationOptions>, SessionAuthenticationConfiguration>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IOptionsChangeTokenSource<SessionAuthenticationOptions>, SessionAuthenticationChangeTokenSource>());

        // HybridCache only when the app has not brought one: an app-provided implementation
        // (or its L2 configuration) is used as is. AddHybridCache is TryAdd-based, so an app that
        // calls it after AddWebsite still configures the same instance.
        if (!services.Any(d => d.ServiceType == typeof(HybridCache)))
            services.AddHybridCache();

        // Explicit, source-free serializer for the cached type: DefaultHybridCache resolves
        // IHybridCacheSerializer<T> from DI before falling back to reflection-based JSON.
        services.TryAddSingleton<IHybridCacheSerializer<CachedSession>, CachedSessionSerializer>();

        services.TryAddSingleton<SessionIdentityCache>();

        // Replace the no-op AddAuthExtension() registers — but not an app's own implementation.
        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(IAuthSessionCache));
        if (existing is null
            || existing.ImplementationInstance is NullAuthSessionCache
            || existing.ImplementationType == typeof(NullAuthSessionCache))
        {
            services.Replace(ServiceDescriptor.Singleton<IAuthSessionCache>(
                sp => sp.GetRequiredService<SessionIdentityCache>()));
        }
    }

    private sealed class SessionAuthenticationConfiguration(IServiceProvider services)
        : IConfigureOptions<SessionAuthenticationOptions>
    {
        public void Configure(SessionAuthenticationOptions options)
            => services.GetService<IConfiguration>()?.GetSection(SessionAuthenticationOptions.SectionName).Bind(options);
    }

    private sealed class SessionAuthenticationChangeTokenSource(IServiceProvider services)
        : IOptionsChangeTokenSource<SessionAuthenticationOptions>
    {
        public string Name => Options.DefaultName;

        public IChangeToken GetChangeToken()
            => services.GetService<IConfiguration>()?.GetSection(SessionAuthenticationOptions.SectionName).GetReloadToken()
               ?? Microsoft.Extensions.FileProviders.NullChangeToken.Singleton;
    }
}
