using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Zonit.Extensions.Tests.Configuration;

public sealed class AppDataTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("zonit-appdata-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private HostApplicationBuilder Builder() => Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
    {
        ContentRootPath = _root,
        EnvironmentName = Environments.Production,
    });

    [Fact]
    public void A_settings_folder_whose_name_starts_with_two_dots_is_inside_the_content_root()
    {
        var folder = Path.Combine(_root, "..settings");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "site.json"), """{"Site":{"Name":"Shop"}}""");

        var builder = Builder().AddAppData(o => o.SettingsPath = "..settings");

        Assert.Equal("Shop", builder.Configuration["Site:Name"]);
    }

    [Fact]
    public void A_settings_path_above_the_content_root_is_rejected()
        => Assert.Throws<ArgumentException>(() => Builder().AddAppData(o => o.SettingsPath = "../elsewhere"));

    [Fact]
    public void A_second_call_adds_nothing()
    {
        var folder = Path.Combine(_root, "AppData", "Settings");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "site.json"), """{"Site":{"Name":"Shop"}}""");

        var builder = Builder();
        builder.AddAppData();
        var count = ((IConfigurationBuilder)builder.Configuration).Sources.Count;
        builder.AddAppData();

        Assert.Equal(count, ((IConfigurationBuilder)builder.Configuration).Sources.Count);
    }
}
