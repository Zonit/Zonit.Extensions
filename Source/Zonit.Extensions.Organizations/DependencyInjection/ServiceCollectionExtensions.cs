using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Zonit.Extensions.Organizations;
using Zonit.Extensions.Organizations.Repositories;
using Zonit.Extensions.Organizations.Services;

namespace Microsoft.Extensions.DependencyInjection;

public static class ZonitOrganizationsServiceCollectionExtensions
{
    public static IServiceCollection AddZonitOrganizations(this IServiceCollection services)
    {
        services.TryAddScoped<IWorkspaceManager, WorkspaceRepository>();
        services.TryAddScoped<IWorkspaceProvider, WorkspaceService>();

        // Safety net: empty workspace if the consumer never wires their own source.
        services.TryAddScoped<IOrganizationSource, NullOrganizationSource>();
        return services;
    }
}