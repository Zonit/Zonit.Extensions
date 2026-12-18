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
        // Validated by a build-time generated validator: an invalid value stops the host; an
        // invalid reload is rejected and logged while the kernel keeps the last valid values.
        services.AddOptions<SessionAuthenticationOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IValidateOptions<SessionAuthenticationOptions>, SessionAuthenticationOptionsValidation>());

        // Bound from "Auth:Session" at resolve time and re-bound on reload, without making
        // IConfiguration a hard requirement — the same tolerant pattern as the Culture options.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IConfigureOptions<SessionAuthenticationOptions>, SessionAuthenticationConfiguration>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IOptionsChangeTokenSource<SessionAuthenticationOptions>, SessionAuthenticationChangeTokenSource>());

        // Meter "Zonit.Extensions.Website" and source-generated logs. Both registrations are
        // idempotent; a web host already has them.
        services.AddLogging();
        services.AddMetrics();
        services.TryAddSingleton<SessionAuthenticationMetrics>();

        // Holds its own bounded MemoryCache rather than the app's IMemoryCache (see the remarks
        // on SessionIdentityCache), so nothing else needs registering.
        services.TryAddSingleton<SessionIdentityCache>();

        // The live circuits an invalidation re-checks at once (this node only).
        services.TryAddSingleton<CircuitSessionRegistry>();

        // Replace the no-op AddAuthExtension() registers — but not an app's own implementation.
        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(IAuthSessionCache) && !d.IsKeyedService);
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
