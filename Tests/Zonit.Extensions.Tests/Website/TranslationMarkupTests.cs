using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Cultures;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

public sealed class TranslationMarkupTests : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly TestRenderer _renderer;

    public TranslationMarkupTests()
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

    private sealed class Page : ExtensionsBase;

    [Fact]
    public async Task TM_encodes_arguments_and_keeps_the_template_markup()
    {
        var page = await _renderer.RenderAsync<Page>();

        var html = page.TM("We sent a code to <strong>{0}</strong>.", "<script>alert(1)</script>").Value;

        Assert.Equal("We sent a code to <strong>&lt;script&gt;alert(1)&lt;/script&gt;</strong>.", html);
    }

    [Fact]
    public async Task TM_inserts_a_MarkupString_argument_as_it_is()
    {
        var page = await _renderer.RenderAsync<Page>();

        var html = page.TM("Read the {0}terms{1}.", (MarkupString)"<a href=\"terms\">", (MarkupString)"</a>").Value;

        Assert.Equal("Read the <a href=\"terms\">terms</a>.", html);
    }

    [Fact]
    public async Task TM_formats_numbers_with_the_scope_culture_and_keeps_letters_readable()
    {
        var page = await _renderer.RenderAsync<Page>();
        _renderer.Services.GetRequiredService<ICultureManager>().SetCulture((Culture)"pl-PL");

        Assert.Equal("1,5 – Łódź", page.TM("{0:N1} – {1}", 1.5m, "Łódź").Value);
    }
}
