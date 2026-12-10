using System.Diagnostics;
using System.Text.Json;
using Zonit.Extensions.Tenants.Settings;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// #29 for the theme cookie: the bootstrap script stamps a choice and renews it in the browser. Runs the
/// generated script in Node against a minimal <c>document</c>; skipped where Node is not installed.
/// </summary>
public class ThemeCookieScriptTests
{
    private const long Now = 1_765_368_000;
    private const long Day = 86_400;

    private static Result Run(string? cookie, string? action = null, AppearanceOptions? options = null)
    {
        var script = AppearanceScript.Build(options ?? new AppearanceOptions(), ColorScheme.System);
        var harness = $$"""
            var jar = {{JsonSerializer.Serialize(cookie is null ? "" : "theme=" + cookie)}};
            var writes = [];
            globalThis.document = {
              get cookie() { return jar; },
              set cookie(v) { writes.push(v); var pair = v.split(';')[0]; jar = /max-age=0(;|$)/.test(v) ? '' : pair; },
              documentElement: { setAttribute: function () {}, classList: { toggle: function () {} }, style: {} },
              readyState: 'complete', addEventListener: function () {}
            };
            globalThis.window = globalThis;
            Date.now = function () { return {{Now}} * 1000; };
            {{script}}
            {{action ?? ""}};
            console.log(JSON.stringify({ writes: writes, get: window.__theme.get() }));
            """;

        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var node = Process.Start(start)!;
        node.StandardInput.Write(harness);
        node.StandardInput.Close();
        var output = node.StandardOutput.ReadToEnd();
        var error = node.StandardError.ReadToEnd();
        node.WaitForExit();
        Assert.True(node.ExitCode == 0, error);

        return JsonSerializer.Deserialize<Result>(output, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    private static string Write(string value, long last, long first, long maxAge)
        => $"theme={value}|{last}|{first};path=/;max-age={maxAge};SameSite=Lax";

    [NodeFact]
    public void No_cookie_writes_nothing()
    {
        var result = Run(null);

        Assert.Empty(result.Writes);
        Assert.Equal("system", result.Get);
    }

    [NodeFact]
    public void A_cookie_from_10x_is_read_and_stamped()
    {
        var result = Run("dark");

        Assert.Equal([Write("dark", Now, Now, 180 * Day)], result.Writes);
        Assert.Equal("dark", result.Get);
    }

    [NodeFact]
    public void A_fresh_cookie_is_left_alone()
    {
        var result = Run($"light|{Now - 29 * Day}|{Now - 100 * Day}");

        Assert.Empty(result.Writes);
        Assert.Equal("light", result.Get);
    }

    [NodeFact]
    public void An_old_cookie_is_renewed_keeping_the_first_write()
        => Assert.Equal([Write("light", Now, Now - 100 * Day, 180 * Day)], Run($"light|{Now - 30 * Day}|{Now - 100 * Day}").Writes);

    [NodeFact]
    public void Renewal_stops_at_the_limit()
    {
        Assert.Equal([Write("dark", Now, Now - 390 * Day, 5 * Day)], Run($"dark|{Now - 40 * Day}|{Now - 390 * Day}").Writes);
        Assert.Empty(Run($"dark|{Now - 40 * Day}|{Now - 395 * Day}").Writes);
    }

    [NodeFact]
    public void Set_stamps_a_new_choice_and_system_deletes_it()
    {
        var chosen = Run($"light|{Now - 1 * Day}|{Now - 300 * Day}", "window.__theme.set('dark')");
        var cleared = Run("dark", "window.__theme.set('system')");

        Assert.Equal(Write("dark", Now, Now, 180 * Day), chosen.Writes.Last());
        Assert.Equal("dark", chosen.Get);
        Assert.Equal("theme=;path=/;max-age=0;SameSite=Lax", cleared.Writes.Last());
        Assert.Equal("system", cleared.Get);
    }

    [NodeFact]
    public void Timing_comes_from_the_options()
    {
        var options = new AppearanceOptions { CookieLifetime = TimeSpan.FromDays(10), CookieRenewAfter = TimeSpan.FromDays(1), CookieMaxAge = null };

        Assert.Equal([Write("dark", Now, Now - 5000 * Day, 10 * Day)], Run($"dark|{Now - 2 * Day}|{Now - 5000 * Day}", options: options).Writes);
    }

    [NodeFact]
    public void Unknown_values_are_not_written()
        => Assert.Empty(Run("purple").Writes);

    private sealed record Result(string[] Writes, string Get);
}

/// <summary>A fact that runs only where <c>node</c> is on the PATH.</summary>
public sealed class NodeFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> Available = new(() =>
    {
        try
        {
            using var node = Process.Start(new ProcessStartInfo("node", "--version") { RedirectStandardOutput = true });
            node!.WaitForExit(10_000);
            return node.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    });

    public NodeFactAttribute()
    {
        if (!Available.Value)
            Skip = "Node.js is not installed.";
    }
}
