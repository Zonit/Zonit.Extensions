using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Zonit.Extensions.Website.Middlewares;

/// <summary>
/// Re-runs a request that ended in an empty 404 as the Site's not-found page, keeping the 404:
/// what <c>UseStatusCodePagesWithReExecute</c> does, for one status code and one page.
/// </summary>
/// <remarks>
/// <para>A route no page matches never reaches the router, so <c>Router.NotFoundPage</c> alone cannot
/// render it. This catches that 404 (and any other empty one) and replays the request at the page's
/// route, in a fresh scope: the first scope's <c>NavigationManager</c> may already be initialized,
/// and a second initialization throws.</para>
/// <para>Only GET and HEAD, only an empty response, and never a request that is already being
/// re-executed.</para>
/// </remarks>
internal sealed class NotFoundReExecuteMiddleware(RequestDelegate next, string route)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);

        if (context.Response.StatusCode != StatusCodes.Status404NotFound
            || context.Response.HasStarted
            || context.Response.ContentLength is > 0
            || !(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            || context.Features.Get<IStatusCodeReExecuteFeature>() is not null
            || context.Features.Get<IStatusCodePagesFeature>() is { Enabled: false })
        {
            return;
        }

        var originalPath = context.Request.Path;
        var originalQuery = context.Request.QueryString;
        var originalServices = context.RequestServices;
        var routeValues = context.Features.Get<IRouteValuesFeature>();

        context.Features.Set<IStatusCodeReExecuteFeature>(new StatusCodeReExecuteFeature
        {
            OriginalPath = originalPath.Value ?? string.Empty,
            OriginalPathBase = context.Request.PathBase.Value ?? string.Empty,
            OriginalQueryString = originalQuery.HasValue ? originalQuery.Value : null,
            Endpoint = context.GetEndpoint(),
            RouteValues = routeValues?.RouteValues is { } values ? new(values) : null,
        });

        context.SetEndpoint(endpoint: null);
        routeValues?.RouteValues?.Clear();
        context.Request.Path = route;
        context.Request.QueryString = QueryString.Empty;

        await using var scope = context.RequestServices.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        context.RequestServices = scope.ServiceProvider;
        try
        {
            await next(context);
        }
        finally
        {
            context.RequestServices = originalServices;
            context.Request.Path = originalPath;
            context.Request.QueryString = originalQuery;
            context.Features.Set<IStatusCodeReExecuteFeature>(null);
        }

        // The page renders with 200 by itself; the visitor asked for something that does not exist.
        if (!context.Response.HasStarted)
            context.Response.StatusCode = StatusCodes.Status404NotFound;
    }
}
