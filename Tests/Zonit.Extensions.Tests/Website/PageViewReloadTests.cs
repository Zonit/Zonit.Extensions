using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>PageViewBase on a real renderer: a route-parameter change reloads the page.</summary>
public sealed class PageViewReloadTests : IAsyncDisposable
{
    private readonly Microsoft.AspNetCore.Builder.WebApplication _app;
    private readonly TestRenderer _renderer;

    public PageViewReloadTests()
    {
        var builder = Microsoft.AspNetCore.Builder.WebApplication.CreateSlimBuilder();
        builder.Services.AddWebsite();
        _app = builder.Build();
        _renderer = new TestRenderer(_app.Services.CreateScope().ServiceProvider);
    }

    public async ValueTask DisposeAsync()
    {
        await _renderer.Dispatcher.InvokeAsync(_renderer.Dispose);
        await _app.DisposeAsync();
    }

    private sealed class ItemPage : PageViewBase<string>
    {
        public static readonly List<int> LoadedIds = [];

        [Parameter] public int Id { get; set; }

        protected override bool PersistentModel => false;

        protected override Task<string?> LoadAsync(CancellationToken cancellationToken)
        {
            LoadedIds.Add(Id);
            return Task.FromResult<string?>($"item {Id}");
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Model);
    }

    private sealed class ItemHost : ComponentBase
    {
        public static ItemHost? Current;

        public int Id { get; set; } = 1;

        protected override void OnInitialized() => Current = this;

        public void Show(int id)
        {
            Id = id;
            StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<ItemPage>(0);
            builder.AddComponentParameter(1, nameof(ItemPage.Id), Id);
            builder.CloseComponent();
        }
    }

    [Fact]
    public async Task A_new_route_parameter_loads_the_new_item_once()
    {
        ItemPage.LoadedIds.Clear();
        await _renderer.RenderAsync<ItemHost>();
        await WaitUntil(() => ItemPage.LoadedIds.Count == 1);

        await _renderer.Dispatcher.InvokeAsync(() => ItemHost.Current!.Show(2));
        await WaitUntil(() => ItemPage.LoadedIds.Count == 2);
        await _renderer.Dispatcher.InvokeAsync(() => ItemHost.Current!.Show(2));
        await Task.Delay(50);

        Assert.Equal([1, 2], ItemPage.LoadedIds);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }
}
