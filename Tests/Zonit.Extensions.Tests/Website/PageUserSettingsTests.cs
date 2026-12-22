using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;
using Zonit.Extensions.Tests.Auth;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>[UserSetting] on a page's view model: loaded before the data, saved after the user's change.</summary>
public sealed class PageUserSettingsTests : IAsyncDisposable
{
    private const string SearchKey = "Zonit.Extensions.Tests.Auth.ProductListModel.Search";

    private static readonly Guid Anna = Guid.CreateVersion7();
    private static readonly Guid Jan = Guid.CreateVersion7();

    private readonly MemoryUserSettings _store = new();
    private readonly WebApplication _app;
    private readonly AsyncServiceScope _scope;
    private readonly TestRenderer _renderer;

    public PageUserSettingsTests()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton<IUserSettingsSource>(_store);
        builder.Services.AddWebsite();
        _app = builder.Build();
        _scope = _app.Services.CreateAsyncScope();
        _renderer = new TestRenderer(_scope.ServiceProvider, interactive: true);
        SignIn(Anna);
    }

    public async ValueTask DisposeAsync()
    {
        await _renderer.Dispatcher.InvokeAsync(_renderer.Dispose);
        await _scope.DisposeAsync();
        await _app.DisposeAsync();
    }

    private void SignIn(Guid user)
        => _scope.ServiceProvider.GetRequiredService<IAuthenticatedRepository>().Initialize(user == Guid.Empty ? Identity.Empty : new Identity(user));

    private class ListPage : PageViewBase<ProductListModel>
    {
        public readonly List<string> Queries = [];
        public Func<ProductListModel, ProductListModel?> Result = model => model;
        public TaskCompletionSource? Gate;

        protected override bool PersistentModel => false;

        public ProductListModel? Data => Model;

        public bool Loading => IsLoading;

        protected override async Task<ProductListModel?> LoadAsync(CancellationToken cancellationToken)
        {
            Queries.Add($"{Model!.Search}/{Model.Sort}/{Model.List.PageSize}");
            if (Gate is { } gate)
                await gate.Task.WaitAsync(cancellationToken);
            return Result(Model);
        }

        /// <summary>What <c>@bind="…" @bind:after="RefreshAsync"</c> compiles to.</summary>
        public Task ChangeAsync(Action<ProductListModel> set, bool refresh = false)
            => EventCallback.Factory.Create(this, () =>
            {
                set(Model!);
                return refresh ? RefreshAsync() : Task.CompletedTask;
            }).InvokeAsync();

        public Task ReloadAsync() => EventCallback.Factory.Create(this, () => RefreshAsync()).InvokeAsync();
    }

    private Task Change(ListPage page, Action<ProductListModel> set, bool refresh = false)
        => _renderer.Dispatcher.InvokeAsync(() => page.ChangeAsync(set, refresh));

    [Fact]
    public async Task Stored_values_are_in_the_model_before_the_data_loads()
    {
        _store[Anna, SearchKey] = "\"lamp\"";
        _store[Anna, "products.sort"] = "\"Cheapest\"";
        _store[Anna, "products.list"] = """{"pageSize":50}""";
        _store[Anna, "products.culture"] = "\"pl-pl\"";

        var page = await _renderer.RenderAsync<ListPage>();

        Assert.Equal(["lamp/Cheapest/50"], page.Queries);
        Assert.Equal(new Culture("pl-pl"), page.Data!.Language);
        Assert.Empty(_store.Writes);
    }

    [Fact]
    public async Task A_change_is_saved_without_any_code_and_only_that_property()
    {
        var page = await _renderer.RenderAsync<ListPage>();

        await Change(page, m => m.Search = "l");
        await Change(page, m => m.Search = "lamp");
        await Eventually.Holds(() => !_store.Writes.IsEmpty);

        Assert.Equal([(Anna, SearchKey, "\"lamp\"")], _store.Writes);
    }

    [Fact]
    public async Task A_change_inside_a_setting_model_is_saved()
    {
        var page = await _renderer.RenderAsync<ListPage>();

        await Change(page, m => m.List.Sort = ProductSort.Cheapest);
        await Eventually.Holds(() => !_store.Writes.IsEmpty);

        Assert.Contains("\"sort\":\"Cheapest\"", _store[Anna, "products.list"]);
    }

    [Fact]
    public async Task A_change_that_reloads_uses_the_new_value()
    {
        var page = await _renderer.RenderAsync<ListPage>();
        page.Result = _ => new ProductListModel { Items = ["one"] };   // a page that builds a new model each time

        await Change(page, m => m.Sort = ProductSort.Cheapest, refresh: true);

        Assert.Equal(["/Popular/20", "/Cheapest/20"], page.Queries);
        Assert.Equal(ProductSort.Cheapest, page.Data!.Sort);
        Assert.Equal(["one"], page.Data.Items);
        await Eventually.Holds(() => _store[Anna, "products.sort"] == "\"Cheapest\"");
        Assert.Single(_store.Writes);
    }

    [Fact]
    public async Task Leaving_the_page_saves_what_is_waiting()
    {
        var page = await _renderer.RenderAsync<ListPage>();
        await Change(page, m => m.Search = "lamp");

        await _renderer.Dispatcher.InvokeAsync(_renderer.Dispose);
        await _scope.DisposeAsync();

        Assert.Equal("\"lamp\"", _store[Anna, SearchKey]);
    }

    [Fact]
    public async Task Another_user_never_sees_or_overwrites_the_previous_ones_settings()
    {
        _store[Anna, SearchKey] = "\"anna\"";
        _store[Jan, "products.sort"] = "\"Newest\"";
        var page = await _renderer.RenderAsync<ListPage>();
        Assert.Equal("anna", page.Data!.Search);

        await _renderer.Dispatcher.InvokeAsync(() => SignIn(Jan));
        await Eventually.Holds(() => page.Queries.Count == 2);

        Assert.Equal(("", ProductSort.Newest), (page.Data!.Search, page.Data.Sort));

        await _renderer.Dispatcher.InvokeAsync(() => SignIn(Guid.Empty));
        await Eventually.Holds(() => page.Queries.Count == 3);
        await Change(page, m => m.Search = "nobody");
        await _scope.DisposeAsync();

        Assert.Empty(_store.Writes);
    }

    [Fact]
    public async Task A_sign_in_during_the_first_load_loads_again()
    {
        SignIn(Guid.Empty);
        _store[Anna, SearchKey] = "\"anna\"";
        var gate = new TaskCompletionSource();
        GatedPage.Gate2 = gate;
        var rendering = _renderer.RenderAsync<GatedPage>();
        await Eventually.Holds(() => GatedPage.Current is { Queries.Count: 1 });

        await _renderer.Dispatcher.InvokeAsync(() => SignIn(Anna));
        GatedPage.Current!.Gate = null;
        gate.SetResult();
        var page = await rendering;
        await Eventually.Holds(() => page.Queries.Count == 2 && !page.Loading);

        Assert.Equal("anna", page.Data!.Search);
    }

    private sealed class GatedPage : ListPage
    {
        public static TaskCompletionSource? Gate2;
        public static GatedPage? Current;

        protected override void OnInitialized()
        {
            Gate = Gate2;
            Current = this;
            base.OnInitialized();
        }
    }

    [Fact]
    public async Task A_page_loads_with_the_defaults_when_the_store_is_down()
    {
        _store.FailReads = true;

        var page = await _renderer.RenderAsync<ListPage>();

        Assert.Equal(["/Popular/20"], page.Queries);
        Assert.Empty(_renderer.Errors);
    }

    [Fact]
    public async Task A_value_over_the_limit_is_not_saved_and_the_page_goes_on()
    {
        var page = await _renderer.RenderAsync<ListPage>();

        await Change(page, m => m.Search = new string('x', 4000));
        await Change(page, m => m.Sort = ProductSort.Newest);
        await Eventually.Holds(() => !_store.Writes.IsEmpty);

        Assert.Equal([(Anna, "products.sort", "\"Newest\"")], _store.Writes);
        Assert.Empty(_renderer.Errors);
    }

    [Fact]
    public async Task A_page_may_find_nothing()
    {
        var page = await _renderer.RenderAsync<ListPage>();
        page.Result = _ => null;
        await Change(page, m => m.Search = "lamp", refresh: true);
        Assert.Null(page.Data);

        page.Result = model => model;
        await Eventually.Holds(() => !_store.Writes.IsEmpty);
        Assert.Equal("\"lamp\"", _store[Anna, SearchKey]);

        // The next load starts from the stored values again, not from the defaults.
        await _renderer.Dispatcher.InvokeAsync(page.ReloadAsync);
        Assert.Equal("lamp", page.Data!.Search);
        await _scope.DisposeAsync();
        Assert.Single(_store.Writes);
    }

    private sealed class SettingsOnlyPage : PageViewBase<ProductListModel>
    {
        protected override bool PersistentModel => false;

        public ProductListModel? Data => Model;
    }

    [Fact]
    public async Task A_page_without_LoadAsync_gets_a_model_with_its_settings()
    {
        _store[Anna, SearchKey] = "\"lamp\"";

        var page = await _renderer.RenderAsync<SettingsOnlyPage>();

        Assert.Equal("lamp", page.Data!.Search);
    }

    // ---- PageEditBase ----

    public sealed class OrderForm
    {
        [UserSetting("orders.currency")]
        public string Currency { get; set; } = "EUR";

        [AutoSave(10)]
        public string? Name { get; set; }
    }

    private sealed class OrderPage : PageEditBase<OrderForm>
    {
        public readonly List<(string Field, object? Old, object? New)> Changes = [];

        protected override bool PersistentModel => false;

        public OrderForm Data => Model;

        public Task ChangeAsync(Action<OrderForm> set, string field)
            => EventCallback.Factory.Create(this, () =>
            {
                set(Model);
                EditContext!.NotifyFieldChanged(new FieldIdentifier(Model, field));
            }).InvokeAsync();

        public Task ResetAsync() => EventCallback.Factory.Create(this, ResetModel).InvokeAsync();

        protected override Task OnModelChanged(string fieldName, object? oldValue, object? newValue, CancellationToken cancellationToken = default)
        {
            Changes.Add((fieldName, oldValue, newValue));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_form_remembers_its_setting_and_keeps_it_after_a_reset()
    {
        _store[Anna, "orders.currency"] = "\"PLN\"";
        var page = await _renderer.RenderAsync<OrderPage>();
        Assert.Equal("PLN", page.Data.Currency);

        await _renderer.Dispatcher.InvokeAsync(() => page.ChangeAsync(m => m.Currency = "USD", nameof(OrderForm.Currency)));
        await _renderer.Dispatcher.InvokeAsync(() => page.ChangeAsync(m => m.Name = "x", nameof(OrderForm.Name)));
        await _renderer.Dispatcher.InvokeAsync(page.ResetAsync);

        Assert.Equal(("USD", null), (page.Data.Currency, page.Data.Name));
        Assert.Equal(("Currency", "PLN", "USD"), page.Changes[0]);
        await Eventually.Holds(() => _store[Anna, "orders.currency"] == "\"USD\"");
    }

    // ---- Static rendering over HTTP ----

    [Route(Path)]
    public sealed class StaticOrderPage : PageEditBase<OrderForm>
    {
        public const string Path = "/test/order";

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "form");
            builder.AddAttribute(1, "method", "post");
            builder.AddAttribute(2, "onsubmit", EventCallback.Factory.Create(this, () => { }));
            builder.AddNamedEvent("onsubmit", "order");
            builder.OpenComponent<AntiforgeryToken>(3);
            builder.CloseComponent();
            builder.CloseElement();
            builder.AddContent(4, $"[{Model.Currency}|{Model.Name}]");
        }
    }

    [Fact]
    public async Task A_static_page_shows_the_setting_and_a_posted_form_keeps_what_was_posted()
    {
        await using var host = await WebsiteTestHost.StartAsync(
            services: s => s.AddSingleton<IUserSettingsSource>(_store),
            website: w => w.AddArea<TestPagesArea>(),
            site: o => o.AddArea<TestPagesArea>());
        const string session = "anna-session-token";
        host.Auth.Add(session, CountingAuthSource.User(Anna));
        _store[Anna, "orders.currency"] = "\"PLN\"";

        using var get = await host.GetAsync(StaticOrderPage.Path, session);
        var html = await get.Content.ReadAsStringAsync();
        Assert.Contains("[PLN|]", html);

        var token = System.Text.RegularExpressions.Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value;
        var cookies = get.Headers.TryGetValues("Set-Cookie", out var set) ? set.Select(c => c.Split(';')[0]) : [];
        using var request = new HttpRequestMessage(HttpMethod.Post, StaticOrderPage.Path)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["_handler"] = "order",
                ["__RequestVerificationToken"] = token,
                ["Model.Currency"] = "USD",
                ["Model.Name"] = "posted",
            }),
        };
        request.Headers.Add("Cookie", string.Join("; ", cookies.Append($"{AuthExtensions.SessionCookieName}={session}")));
        using var post = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.Contains("[USD|posted]", await post.Content.ReadAsStringAsync());
    }
}
