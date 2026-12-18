using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Website;
using Zonit.Extensions.Website.Breadcrumbs.Services;

namespace Zonit.Extensions;

internal static class ServiceCollectionBreadcrumbsExtensions
{
    internal static IServiceCollection AddBreadcrumbsExtension(this IServiceCollection services)
    {
        services.AddScoped<IBreadcrumbsProvider, BreadcrumbsService>();

        return services;
    }
}