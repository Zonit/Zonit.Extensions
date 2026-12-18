using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>PageEditBase field events on a real renderer: debounced auto-save and failures.</summary>
public sealed class PageEditAutoSaveTests : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly TestRenderer _renderer;

    public PageEditAutoSaveTests()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddWebsite();
        _app = builder.Build();
        _renderer = new TestRenderer(_app.Services.CreateScope().ServiceProvider);
    }

    public async ValueTask DisposeAsync()
    {
        await _renderer.Dispatcher.InvokeAsync(_renderer.Dispose);
        await _app.DisposeAsync();
    }

    public sealed class Form
    {
        // Long enough that three changes in a row land inside one debounce window under a loaded test run.
        [AutoSave(400)]
        public string? Name { get; set; } = "start";

        public string? Note { get; set; }
    }

    private sealed class FormPage : PageEditBase<Form>
    {
        public readonly List<(object? Old, object? New)> Saves = [];
        public readonly List<Exception> SaveErrors = [];
        public bool FailSave;
        public bool FailModelChanged;
        public bool SavedOnDispatcher = true;

        protected override bool PersistentModel => false;

        public EditContext Context => EditContext!;

        public Form Data => Model;

        protected override Task AutoSaveAsync(string fieldName, object? oldValue, object? newValue, CancellationToken cancellationToken = default)
        {
            SavedOnDispatcher &= SynchronizationContext.Current is not null;
            if (FailSave)
                throw new InvalidOperationException("save failed");
            Saves.Add((oldValue, newValue));
            return Task.CompletedTask;
        }

        protected override Task HandleFieldAutoSaveError(string fieldName, Exception exception, CancellationToken cancellationToken = default)
        {
            SaveErrors.Add(exception);
            return Task.CompletedTask;
        }

        protected override Task OnModelChanged(string fieldName, object? oldValue, object? newValue, CancellationToken cancellationToken = default)
            => FailModelChanged ? throw new InvalidOperationException("model changed failed") : Task.CompletedTask;
    }

    private Task Change(FormPage page, string field, Action<Form> set)
        => _renderer.Dispatcher.InvokeAsync(() =>
        {
            set(page.Data);
            page.Context.NotifyFieldChanged(new FieldIdentifier(page.Data, field));
        });

    [Fact]
    public async Task A_burst_of_changes_is_saved_once_with_the_value_from_before_the_burst()
    {
        var page = await _renderer.RenderAsync<FormPage>();

        await Change(page, nameof(Form.Name), f => f.Name = "a");
        await Change(page, nameof(Form.Name), f => f.Name = "ab");
        await Change(page, nameof(Form.Name), f => f.Name = "abc");
        await WaitUntil(() => page.Saves.Count == 1);
        await Task.Delay(500);

        Assert.Equal([((object?)"start", (object?)"abc")], page.Saves);
        Assert.True(page.SavedOnDispatcher);

        await Change(page, nameof(Form.Name), f => f.Name = "abcd");
        await WaitUntil(() => page.Saves.Count == 2);
        Assert.Equal(("abc", "abcd"), (page.Saves[1].Old, page.Saves[1].New));
    }

    [Fact]
    public async Task A_failing_save_goes_to_HandleFieldAutoSaveError()
    {
        var page = await _renderer.RenderAsync<FormPage>();
        page.FailSave = true;

        await Change(page, nameof(Form.Name), f => f.Name = "x");
        await WaitUntil(() => page.SaveErrors.Count == 1);

        Assert.Empty(_renderer.Errors);
    }

    [Fact]
    public async Task A_failing_OnModelChanged_reaches_the_renderer()
    {
        var page = await _renderer.RenderAsync<FormPage>();
        page.FailModelChanged = true;

        await Change(page, nameof(Form.Note), f => f.Note = "x");
        await WaitUntil(() => _renderer.Errors.Count == 1);

        Assert.IsType<InvalidOperationException>(_renderer.Errors[0]);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }
}
