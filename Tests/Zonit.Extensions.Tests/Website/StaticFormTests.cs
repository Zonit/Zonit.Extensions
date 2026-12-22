using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>A PageEditBase page rendered statically: the submitted values reach the handler and the answer.</summary>
public class StaticFormTests
{
    public sealed class ContactForm
    {
        public string? Name { get; set; } = "nobody";
    }

    [Route(Path)]
    public sealed class ContactPage : PageEditBase<ContactForm>
    {
        public const string Path = "/test/contact";

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "form");
            builder.AddAttribute(1, "method", "post");
            builder.AddAttribute(2, "onsubmit", EventCallback.Factory.Create(this, () => { }));
            builder.AddNamedEvent("onsubmit", "contact");
            builder.OpenComponent<AntiforgeryToken>(3);
            builder.CloseComponent();
            builder.CloseElement();
            builder.AddContent(4, $"[{Model.Name}]");
        }
    }

    [Fact]
    public async Task A_submitted_form_keeps_its_values_without_a_LoadAsync()
    {
        await using var host = await WebsiteTestHost.StartAsync(
            website: w => w.AddArea<TestPagesArea>(),
            site: o => o.AddArea<TestPagesArea>());

        using var get = await host.GetAsync(ContactPage.Path);
        var html = await get.Content.ReadAsStringAsync();
        Assert.Contains("[nobody]", html);

        using var request = new HttpRequestMessage(HttpMethod.Post, ContactPage.Path)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["_handler"] = "contact",
                ["__RequestVerificationToken"] = Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value,
                ["Model.Name"] = "posted",
            }),
        };
        if (get.Headers.TryGetValues("Set-Cookie", out var cookies))
            request.Headers.Add("Cookie", string.Join("; ", cookies.Select(c => c.Split(';')[0])));
        using var post = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.Contains("[posted]", await post.Content.ReadAsStringAsync());
    }
}
