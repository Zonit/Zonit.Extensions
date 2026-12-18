using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Zonit.Extensions.Projects;
using Zonit.Extensions.Projects.Repositories;
using Zonit.Extensions.Projects.Services;

namespace Microsoft.Extensions.DependencyInjection;

public static class ZonitProjectsServiceCollectionExtensions
{
    public static IServiceCollection AddZonitProjects(this IServiceCollection services)
    {
        services.TryAddScoped<ICatalogManager, CatalogRepository>();
        services.TryAddScoped<ICatalogProvider, CatalogService>();

        // Safety net: empty catalog if the consumer never wires their own source.
        services.TryAddScoped<IProjectSource, NullProjectSource>();
        return services;
    }
}