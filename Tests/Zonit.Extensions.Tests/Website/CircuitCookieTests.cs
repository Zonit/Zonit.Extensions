using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website.Cookies.Models;
using Zonit.Extensions.Website.Cookies.Repositories;
using Zonit.Extensions.Website.Hydration;

namespace Zonit.Extensions.Tests.Website;

/// <summary>What the cookie bridge writes into the prerender state that a circuit (or the page) reads.</summary>
public class CircuitCookieTests
{
    private sealed class CapturingStore : IPersistentComponentStateStore
    {
        public IDictionary<string, byte[]> State { get; private set; } = new Dictionary<string, byte[]>();

        public Task<IDictionary<string, byte[]>> GetPersistedStateAsync() => Task.FromResult(State);

        public Task PersistStateAsync(IReadOnlyDictionary<string, byte[]> state)
        {
            State = state.ToDictionary();
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Only_listed_cookies_are_persisted_and_never_the_session_token()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddWebsite();
        builder.Services.AddCircuitCookies("ui.theme", "Session");
        await using var app = builder.Build();
        var scope = app.Services.CreateScope().ServiceProvider;

        var repository = scope.GetRequiredService<ICookiesRepository>();
        repository.Initialize([
            new CookieModel { Name = "ui.theme", Value = "dark" },
            new CookieModel { Name = "Session", Value = "secret-token" },
            new CookieModel { Name = ".AspNetCore.Antiforgery.x", Value = "af" },
            new CookieModel { Name = "tracking", Value = "t" },
        ]);

        var manager = new ComponentStatePersistenceManager(NullLogger<ComponentStatePersistenceManager>.Instance, scope);
        var bridge = scope.GetServices<IPersistentStateProvider>().OfType<CookieStateBridge>().Single();
        bridge.RegisterPersist(manager.State);

        var store = new CapturingStore();
        var renderer = new TestRenderer(scope);
        await renderer.Dispatcher.InvokeAsync(() => manager.PersistStateAsync(store, renderer));

        var persisted = string.Concat(store.State.Values.Select(Encoding.UTF8.GetString));
        Assert.Contains("dark", persisted);
        Assert.DoesNotContain("secret-token", persisted);
        Assert.DoesNotContain("af\"", persisted);
        Assert.DoesNotContain("tracking", persisted);
    }
}
