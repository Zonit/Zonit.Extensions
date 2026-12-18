using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Website.Cookies;

namespace Zonit.Extensions.Website.Cookies
{
    /// <summary>
    /// The request cookies an interactive circuit can read through <c>ICookieProvider</c>.
    /// </summary>
    /// <remarks>
    /// <para>A circuit has no request, so the cookies of the prerender request are carried into it in
    /// the persisted component state. In Auto and WebAssembly render modes that state is readable by
    /// script in the page, so carrying every cookie would hand an HttpOnly cookie (the session token,
    /// the antiforgery token) to JavaScript. Only the names listed here travel.</para>
    /// <para>The Site's appearance (theme) cookie is always included; the culture travels on its own. The session cookie and
    /// <c>.AspNetCore.*</c> cookies never are, even when listed: a circuit reads the signed-in identity
    /// through <c>IAuthenticatedProvider</c>.</para>
    /// </remarks>
    public sealed class CircuitCookieOptions
    {
        /// <summary>Cookie names to carry into an interactive circuit, case-insensitive.</summary>
        public ISet<string> Names { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether <paramref name="name"/> may never leave the server, whatever is listed.</summary>
        internal static bool IsServerOnly(string name)
            => string.Equals(name, Zonit.Extensions.Auth.AuthExtensions.SessionCookieName, StringComparison.OrdinalIgnoreCase)
               || name.StartsWith(".AspNetCore.", StringComparison.OrdinalIgnoreCase);
    }
}

namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>Registration of the cookies an interactive circuit can read.</summary>
    public static class CircuitCookieServiceCollectionExtensions
    {
        /// <summary>
        /// Lets interactive components read the request cookies <paramref name="names"/> through
        /// <c>ICookieProvider</c>. See <see cref="CircuitCookieOptions"/>.
        /// </summary>
        public static IServiceCollection AddCircuitCookies(this IServiceCollection services, params string[] names)
        {
            ArgumentNullException.ThrowIfNull(services);
            return services.Configure<CircuitCookieOptions>(o =>
            {
                foreach (var name in names)
                    o.Names.Add(name);
            });
        }
    }
}
