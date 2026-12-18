using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Tenants;
using Zonit.Extensions.Tenants.Settings;

namespace Zonit.Extensions.Tests.Tenants;

/// <summary>Settings read from appsettings with no ITenantSource: the SeoMatch and Torodeo path.</summary>
public class TenantConfigurationTests
{
    private static ITenantProvider Provider(params (string Key, string Value)[] values)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddTenantsExtension();
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<ITenantProvider>();
    }

    [Fact]
    public void A_dictionary_entry_that_looks_like_a_number_or_bool_stays_text()
    {
        var provider = Provider(
            ("Tenants:social_media:Facebook", "https://facebook.com/acme"),
            ("Tenants:social_media:Custom:founded", "2026"),
            ("Tenants:social_media:Custom:verified", "true"),
            ("Tenants:social_media:Custom:mastodon", "https://mastodon.social/@acme"));

        var model = provider.GetSetting<SocialMediaSetting>().Value;

        Assert.Equal("https://facebook.com/acme", model.Facebook);
        Assert.Equal("2026", model.Custom["founded"]);
        Assert.Equal("true", model.Custom["verified"]);
        Assert.Equal("https://mastodon.social/@acme", model.Custom["mastodon"]);
    }

    [Fact]
    public void A_keyed_options_registration_does_not_break_AddTenantsExtension()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton("other", new TenantSettingsOptions());

        services.AddTenantsExtension();

        Assert.Contains(services, d => d.ServiceType == typeof(TenantSettingsOptions) && !d.IsKeyedService);
    }
}
