using Microsoft.AspNetCore.Builder;
using Zonit.Extensions.Website.Cookies.Middlewares;

namespace Zonit.Extensions;

internal static class MiddlewareCookiesExtensions
{
    internal static IApplicationBuilder UseCookiesExtension(this IApplicationBuilder builder)
    {
        builder.UseMiddleware<CookieMiddleware>();

        return builder;
    }
}