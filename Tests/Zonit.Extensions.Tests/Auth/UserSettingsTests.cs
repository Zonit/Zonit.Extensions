using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;
using Zonit.Extensions.Auth.Services;
using Zonit.Extensions.Auth.Settings;
using Zonit.Extensions.Tests.Infrastructure;

namespace Zonit.Extensions.Tests.Auth;

/// <summary>IAuthenticatedProvider's settings: reading, saving, and the batch written behind a page.</summary>
public sealed class UserSettingsTests : IAsyncDisposable
{
    private static readonly Guid User = Guid.CreateVersion7();

    private readonly MemoryUserSettings _store = new();
    private readonly ServiceProvider _services;
    private readonly AsyncServiceScope _scope;

    public UserSettingsTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<IUserSettingsSource>(_store)
            .AddZonitAuth()
            .BuildServiceProvider();
        _scope = _services.CreateAsyncScope();
        _scope.ServiceProvider.GetRequiredService<IAuthenticatedRepository>().Initialize(new Identity(User));
    }

    private IAuthenticatedProvider Authenticated => _scope.ServiceProvider.GetRequiredService<IAuthenticatedProvider>();

    private UserSettingsService Service => _scope.ServiceProvider.GetRequiredService<UserSettingsService>();

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    [Fact]
    public async Task A_setting_nobody_saved_has_its_defaults()
    {
        var list = await Authenticated.GetSettingAsync<ProductListSettings>();

        Assert.Equal(ProductSort.Newest, list.Sort);
        Assert.Equal(20, list.PageSize);
        Assert.Equal(["name"], list.Columns);
    }

    [Fact]
    public async Task A_saved_setting_is_stored_under_its_key_with_enums_by_name()
    {
        await Authenticated.SetSettingAsync(new ProductListSettings { Sort = ProductSort.Cheapest, PageSize = 50, Columns = ["name", "żółty"] });

        Assert.Equal("""{"sort":"Cheapest","pageSize":50,"second":null,"columns":["name","żółty"]}""", _store[User, "products.list"]);
        var list = await Authenticated.GetSettingAsync<ProductListSettings>();
        Assert.Equal((ProductSort.Cheapest, 50), (list.Sort, list.PageSize));
        Assert.Equal(["name", "żółty"], list.Columns);
    }

    [Fact]
    public async Task Changing_the_returned_model_stores_nothing()
    {
        var list = await Authenticated.GetSettingAsync<ProductListSettings>();
        list.PageSize = 99;

        Assert.Equal(20, (await Authenticated.GetSettingAsync<ProductListSettings>()).PageSize);
        Assert.Empty(_store.Writes);
    }

    [Fact]
    public async Task Reset_removes_the_stored_value()
    {
        await Authenticated.SetSettingAsync(new ProductListSettings { PageSize = 50 });
        await Authenticated.ResetSettingAsync<ProductListSettings>();

        Assert.Null(_store[User, "products.list"]);
        Assert.Equal(20, (await Authenticated.GetSettingAsync<ProductListSettings>()).PageSize);
    }

    [Theory]
    [InlineData("""{"pageSize":50}""", 50)]                       // properties added since keep their defaults
    [InlineData("""{"pageSize":50,"removed":true}""", 50)]        // properties removed since are ignored
    [InlineData("""{"pageSize":50,"sort":1}""", 50)]              // an enum stored as a number is read
    [InlineData("""{"pageSize":50,"sort":"Gone"}""", 20)]         // unreadable: the defaults, never an exception
    [InlineData("not json", 20)]
    [InlineData("null", 20)]
    public async Task Older_values_are_read(string stored, int pageSize)
    {
        _store[User, "products.list"] = stored;

        Assert.Equal(pageSize, (await Authenticated.GetSettingAsync<ProductListSettings>()).PageSize);
    }

    [Fact]
    public async Task Without_a_signed_in_user_settings_are_the_defaults_and_are_not_stored()
    {
        _scope.ServiceProvider.GetRequiredService<IAuthenticatedRepository>().Initialize(Identity.Empty);

        await Authenticated.SetSettingAsync(new ProductListSettings { PageSize = 50 });
        await Authenticated.ResetSettingAsync<ProductListSettings>();

        Assert.Equal(20, (await Authenticated.GetSettingAsync<ProductListSettings>()).PageSize);
        Assert.Empty(_store.Writes);
    }

    [Fact]
    public async Task Without_a_source_settings_are_the_defaults()
    {
        await using var services = new ServiceCollection().AddZonitAuth().BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IAuthenticatedRepository>().Initialize(new Identity(User));
        var authenticated = scope.ServiceProvider.GetRequiredService<IAuthenticatedProvider>();

        await authenticated.SetSettingAsync(new ProductListSettings { PageSize = 50 });

        Assert.Equal(20, (await authenticated.GetSettingAsync<ProductListSettings>()).PageSize);
    }

    [Fact]
    public async Task A_setting_over_the_limit_throws_when_saved_in_code()
        => await Assert.ThrowsAsync<ArgumentException>(async () =>
            await Authenticated.SetSettingAsync(new NoteSettings { Text = new string('x', 4000) }));

    [Fact]
    public async Task Queued_changes_are_read_back_at_once_and_written_together()
    {
        Service.Queue("products.sort", "\"a\"");
        Service.Queue("products.sort", "\"b\"");
        Service.Queue("products.search", "\"x\"");

        Assert.Equal("\"b\"", (await Service.ReadAsync(default))["products.sort"]);
        Assert.Empty(_store.Writes);

        await Eventually.Holds(() => _store.Writes.Count == 2);
        Assert.Equal("\"b\"", _store[User, "products.sort"]);
    }

    [Fact]
    public async Task Closing_the_scope_writes_what_is_waiting()
    {
        Service.Queue("products.sort", "\"a\"");
        await _scope.DisposeAsync();

        Assert.Equal("\"a\"", _store[User, "products.sort"]);
    }

    [Fact]
    public async Task A_failed_write_is_tried_again()
    {
        _store.FailWrites = 1;
        Service.Queue("products.sort", "\"a\"");
        await Eventually.Holds(() => _store.FailWrites == 0);

        await _scope.DisposeAsync();

        Assert.Equal("\"a\"", _store[User, "products.sort"]);
    }

    [Fact]
    public async Task An_explicit_save_wins_over_a_change_still_waiting()
    {
        Service.Queue("products.list", """{"pageSize":10}""");
        await Authenticated.SetSettingAsync(new ProductListSettings { PageSize = 50 });
        await _scope.DisposeAsync();

        Assert.Contains("50", _store[User, "products.list"]);
        Assert.Single(_store.Writes);
    }

    [Fact]
    public void Keys_are_checked_and_belong_to_one_type()
    {
        var keys = new UserSettingKeys();

        Assert.Equal("products.list", keys.Checked("products.list", typeof(int)));
        Assert.Equal("products.list", keys.Checked("products.list", typeof(int)));
        Assert.Throws<InvalidOperationException>(() => keys.Checked("products.list", typeof(string)));
        foreach (var invalid in new[] { "", "Products", "products list", new string('a', 201) })
            Assert.Throws<InvalidOperationException>(() => keys.Checked(invalid, typeof(int)));
    }

    [Fact]
    public void Two_plugins_on_one_key_stop_the_application()
    {
        var keys = new UserSettingKeys();
        keys.Register("list", typeof(int));
        keys.Register("list", typeof(int));
        keys.ThrowIfConflicting();

        keys.Register("list", typeof(string));

        var error = Assert.Throws<InvalidOperationException>(keys.ThrowIfConflicting);
        Assert.Contains("System.Int32", error.Message);
        Assert.Contains("System.String", error.Message);
    }

    [Fact]
    public void The_generator_describes_every_supported_shape_without_reflection()
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(
                Zonit.Extensions.Auth.Generated.UserSettingsJsonMetadata.Default,
                Zonit.Extensions.Json.PrimitiveJsonResolver.Default),
        };

        foreach (var property in typeof(ProductListModel).GetProperties().Where(p => p.IsDefined(typeof(UserSettingAttribute), false)))
        {
            var model = new ProductListModel { Tags = [ProductSort.Popular], Days = [1, null] };
            var json = JsonSerializer.Serialize(property.GetValue(model), options.GetTypeInfo(property.PropertyType));
            var back = JsonSerializer.Deserialize(json, options.GetTypeInfo(property.PropertyType));

            Assert.Equal(json, JsonSerializer.Serialize(back, options.GetTypeInfo(property.PropertyType)));
        }
    }

    [Fact]
    public void A_property_is_stored_under_its_models_name_unless_it_has_a_key()
    {
        Assert.Equal(
            ["Zonit.Extensions.Tests.Auth.ProductListModel.Search", "products.sort", "products.list", "products.culture", "products.tags", "products.days"],
            UserSettingMember.Of(typeof(ProductListModel)).Select(m => m.Key));

        Assert.Contains("Zonit.Extensions.Tests.Auth.ArchivedProductListModel.Search",
            UserSettingMember.Of(typeof(ArchivedProductListModel)).Select(m => m.Key));
    }

    /// <summary>A setting in an assembly the generator did not run on still finds its key.</summary>
    [Fact]
    public void A_key_is_found_without_the_generator()
        => Assert.Equal("hidden.key", UserSettingsMetadata.KeyOf(typeof(Hidden)));

    // Private on purpose: the generator cannot name it (ZONITUS0004, off in the project file).
    private sealed class Hidden : IUserSetting
    {
        static string IUserSetting.Key => "hidden.key";
    }
}
