using Microsoft.AspNetCore.Components.Endpoints;
using Microsoft.AspNetCore.Http;

namespace Zonit.Extensions.Website.Middlewares;

/// <summary>
/// Answers a form post that its page can no longer take with "see the page again" (303 to a GET)
/// instead of the framework's bare 400 text.
/// </summary>
/// <remarks>
/// <para>A tab left open goes stale: the visitor signed out in another tab (the antiforgery token no
/// longer fits), or the form the post names is no longer rendered. Static rendering then refuses the
/// token or finds no form with the posted name and answers 400 with a line of text. A GET of the same
/// page shows the visitor where they stand now.</para>
/// <para>Only POSTs to Razor component pages, only a 400, decided while the response starts (the form
/// is never read here). When the page already chose where to go (a <c>Location</c> is set), that
/// address wins. Nothing runs that a GET of the page would not run, so the redirect gives an attacker
/// nothing. Turn it off with <see cref="SiteOptions.StalePostRedirect"/>.</para>
/// </remarks>
internal static class StalePostRedirect
{
    public static Task Invoke(HttpContext context, RequestDelegate next)
    {
        if (HttpMethods.IsPost(context.Request.Method)
            && context.GetEndpoint()?.Metadata.GetMetadata<ComponentTypeMetadata>() is not null)
        {
            context.Response.OnStarting(static state =>
            {
                Apply((HttpContext)state);
                return Task.CompletedTask;
            }, context);
        }

        return next(context);
    }

    internal static void Apply(HttpContext context)
    {
        var response = context.Response;
        if (response.StatusCode != StatusCodes.Status400BadRequest)
            return;

        var request = context.Request;
        var chosen = response.Headers.Location.ToString();
        response.StatusCode = StatusCodes.Status303SeeOther;
        response.Headers.Location = chosen.Length > 0
            ? chosen
            : $"{request.PathBase}{request.Path}{request.QueryString}";
    }
}
