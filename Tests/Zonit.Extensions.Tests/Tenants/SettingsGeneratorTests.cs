using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Tenants;
using Zonit.Extensions.Tests.Tenants.First;
using Zonit.Extensions.Tests.Tenants.Second;

namespace Zonit.Extensions.Tests.Tenants;

/// <summary>
/// The settings generator ran on this assembly (see SettingModels.cs): the models compile, and the
/// metadata it emitted describes them completely.
/// </summary>
public class SettingsGeneratorTests
{
    private static readonly JsonSerializerOptions Options = new()
    {
        // The generated resolver describes the models; scalars come from the default resolver here
        // (the package supplies its own scalar resolver at runtime).
        TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(
            Zonit.Extensions.Tenants.Generated.TenantSettingsJsonMetadata.Default,
            new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver()),
        PropertyNameCaseInsensitive = true,
    };

    [Fact]
    public void Generated_metadata_covers_inherited_init_renamed_and_keyword_members()
    {
        var model = JsonSerializer.Deserialize<ShapedModel>(
            """{"inherited":"base","own":"own","frozen":"init","renamed_key":"renamed","Renamed":"wrong","ignored":"set","event":"kw"}""",
            Options)!;

        Assert.Equal("base", model.Inherited);
        Assert.Equal("own", model.Own);
        Assert.Equal("init", model.Frozen);
        Assert.Equal("renamed", model.Renamed);
        Assert.Equal("default", model.Ignored);
        Assert.Equal("kw", model.@event);
    }

    [Fact]
    public void Generated_metadata_writes_the_renamed_key_and_skips_the_ignored_member()
    {
        var json = JsonSerializer.Serialize(new ShapedModel { Renamed = "r", Inherited = "i" }, Options);

        Assert.Contains("\"renamed_key\":\"r\"", json);
        Assert.Contains("\"Inherited\":\"i\"", json);
        Assert.DoesNotContain("Ignored", json);
    }

    [Fact]
    public void Settings_from_two_namespaces_hydrate_from_configuration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Tenants:shaped:Inherited"] = "base",
                ["Tenants:shaped:Frozen"] = "init",
                ["Tenants:plain:Count"] = "3",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddTenantsExtension();
        var provider = services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<ITenantProvider>();

        Assert.Equal("base", provider.GetSetting<ShapedSetting>().Value.Inherited);
        Assert.Equal("init", provider.GetSetting<ShapedSetting>().Value.Frozen);
        Assert.Equal(3, provider.GetSetting<PlainSetting>().Value.Count);
    }
}
