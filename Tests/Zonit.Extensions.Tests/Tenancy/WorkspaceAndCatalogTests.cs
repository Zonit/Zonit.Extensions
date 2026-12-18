using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Organizations;
using Zonit.Extensions.Projects;

namespace Zonit.Extensions.Tests.Tenancy;

/// <summary>The selected organization and project, as the managers set them and the providers read them.</summary>
public class WorkspaceAndCatalogTests
{
    private static IServiceProvider Scope()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddZonitOrganizations();
        services.AddZonitProjects();
        return services.BuildServiceProvider().CreateScope().ServiceProvider;
    }

    [Fact]
    public void The_selected_organization_reaches_the_provider_with_a_display_name()
    {
        var scope = Scope();
        var id = Guid.NewGuid();
        var changes = 0;
        var provider = scope.GetRequiredService<IWorkspaceProvider>();
        provider.OnChange += () => changes++;

        scope.GetRequiredService<IWorkspaceManager>().Initialize(new Zonit.Extensions.Organizations.StateModel
        {
            Workspace = new WorkspaceModel { Organization = new OrganizationModel { Id = id, Name = new string('x', Title.MaxLength + 20) } },
        });

        Assert.Equal(id, provider.Organization.Id);
        Assert.Equal(Title.MaxLength, provider.Organization.Name.Value.Length); // too long for Title: shortened, not lost
        Assert.True(changes >= 1);
    }

    [Fact]
    public void The_selected_project_reaches_the_provider()
    {
        var scope = Scope();
        var id = Guid.NewGuid();

        scope.GetRequiredService<ICatalogManager>().Initialize(new Zonit.Extensions.Projects.StateModel
        {
            Catalog = new CatalogModel { Project = new ProjectModel { Id = id, Name = "Shop" } },
            Projects = [new ProjectModel { Id = id, Name = "Shop" }],
        });

        var provider = scope.GetRequiredService<ICatalogProvider>();
        Assert.Equal(id, provider.Project.Id);
        Assert.Equal("Shop", provider.Project.Name.Value);
    }

    [Fact]
    public void Nothing_selected_is_Empty()
    {
        var scope = Scope();

        Assert.Equal(Organization.Empty, scope.GetRequiredService<IWorkspaceProvider>().Organization);
        Assert.Equal(Project.Empty, scope.GetRequiredService<ICatalogProvider>().Project);
    }
}
