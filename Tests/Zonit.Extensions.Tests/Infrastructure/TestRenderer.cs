#pragma warning disable BL0006 // A test renderer is framework plumbing by definition.
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.Logging.Abstractions;

namespace Zonit.Extensions.Tests.Infrastructure;

/// <summary>
/// A bare Blazor renderer for component tests: renders a root component, records the exceptions
/// the renderer would surface (an ErrorBoundary or the circuit) and keeps the scoped services.
/// </summary>
internal sealed class TestRenderer(IServiceProvider services, bool interactive = false)
    : Renderer(services, NullLoggerFactory.Instance)
{
    public IServiceProvider Services { get; } = services;

    public List<Exception> Errors { get; } = [];

    protected override RendererInfo RendererInfo { get; } = new("Test", interactive);

    public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

    public Task<T> RenderAsync<T>() where T : IComponent
        => Dispatcher.InvokeAsync(async () =>
        {
            var component = (T)InstantiateComponent(typeof(T));
            var id = AssignRootComponentId(component);
            await RenderRootComponentAsync(id, ParameterView.Empty);
            return component;
        });

    protected override void HandleException(Exception exception)
    {
        lock (Errors)
            Errors.Add(exception);
    }

    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;
}
