using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// The component bases on a real renderer: refreshes run on the dispatcher, are awaited and
/// serialized, and a route-parameter change reloads a view page.
/// </summary>
public sealed class ComponentRefreshTests : IAsyncDisposable
{
    private readonly Microsoft.AspNetCore.Builder.WebApplication _app;
    private readonly TestRenderer _renderer;

    public ComponentRefreshTests()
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

    private sealed class AuthAwareComponent : ExtensionsBase
    {
        public static int Loads;
        public static int Refreshes;
        public static bool RanOnDispatcher = true;
        public static RefreshReason? LastReason;

        protected override Task OnInitializedAsync(CancellationToken cancellationToken)
        {
            Loads++;
            _ = Authenticated.Current; // subscribes
            return Task.CompletedTask;
        }

        protected override async Task OnRefreshAsync(RefreshReason reason, CancellationToken cancellationToken)
        {
            Refreshes++;
            LastReason = reason;
            RanOnDispatcher &= SynchronizationContext.Current is not null;
            await base.OnRefreshAsync(reason, cancellationToken);
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Loads);
    }

    [Fact]
    public async Task A_sign_in_refreshes_a_component_that_reads_the_identity()
    {
        AuthAwareComponent.Loads = 0;
        AuthAwareComponent.Refreshes = 0;
        await _renderer.RenderAsync<AuthAwareComponent>();

        var repository = _renderer.Services.GetRequiredService<IAuthenticatedRepository>();
        await Task.Run(() => repository.Initialize(new Identity(Guid.NewGuid(), new Title("Jane"), [], [])));
        await WaitUntil(() => AuthAwareComponent.Refreshes == 1);

        Assert.Equal(RefreshReason.Authentication, AuthAwareComponent.LastReason);
        Assert.Equal(2, AuthAwareComponent.Loads);
        Assert.True(AuthAwareComponent.RanOnDispatcher);
    }

    private sealed class FailingRefreshComponent : ExtensionsBase
    {
        protected override Task OnInitializedAsync(CancellationToken cancellationToken)
        {
            _ = Authenticated.Current;
            return Task.CompletedTask;
        }

        protected override Task OnRefreshAsync(RefreshReason reason, CancellationToken cancellationToken)
            => throw new InvalidOperationException("refresh failed");
    }

    [Fact]
    public async Task A_failing_refresh_reaches_the_renderer_instead_of_crashing_the_process()
    {
        await _renderer.RenderAsync<FailingRefreshComponent>();

        var repository = _renderer.Services.GetRequiredService<IAuthenticatedRepository>();
        repository.Initialize(new Identity(Guid.NewGuid()));
        await WaitUntil(() => _renderer.Errors.Count > 0);

        Assert.IsType<InvalidOperationException>(_renderer.Errors[0]);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }
}
