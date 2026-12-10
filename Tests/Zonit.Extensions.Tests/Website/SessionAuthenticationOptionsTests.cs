using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// <c>Auth:Session</c> is validated by a build-time generated validator: every value between zero
/// (off) and one day.
/// </summary>
public class SessionAuthenticationOptionsTests
{
    private static readonly SessionAuthenticationOptionsValidator Validator = new();

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("00:00:10")]
    [InlineData("1.00:00:00")]
    public void Zero_up_to_one_day_is_valid(string value)
    {
        var span = TimeSpan.Parse(value);
        var options = new SessionAuthenticationOptions
        {
            CacheDuration = span,
            UnknownTokenCacheDuration = span,
            TicketLifetime = span,
        };

        Assert.True(Validator.Validate(null, options).Succeeded);
    }

    [Theory]
    [InlineData(nameof(SessionAuthenticationOptions.CacheDuration), "-00:00:00.0000001")]
    [InlineData(nameof(SessionAuthenticationOptions.CacheDuration), "1.00:00:00.0000001")]
    [InlineData(nameof(SessionAuthenticationOptions.UnknownTokenCacheDuration), "-00:00:01")]
    [InlineData(nameof(SessionAuthenticationOptions.UnknownTokenCacheDuration), "2.00:00:00")]
    [InlineData(nameof(SessionAuthenticationOptions.TicketLifetime), "-00:10:00")]
    [InlineData(nameof(SessionAuthenticationOptions.TicketLifetime), "10675199.02:48:05.4775807")]   // TimeSpan.MaxValue: now + it overflows
    public void Negative_or_longer_than_a_day_is_rejected(string property, string value)
    {
        var options = new SessionAuthenticationOptions();
        var span = TimeSpan.Parse(value);
        switch (property)
        {
            case nameof(SessionAuthenticationOptions.CacheDuration): options.CacheDuration = span; break;
            case nameof(SessionAuthenticationOptions.UnknownTokenCacheDuration): options.UnknownTokenCacheDuration = span; break;
            default: options.TicketLifetime = span; break;
        }

        var result = Validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains($"{property}: must be between 00:00:00 and 1.00:00:00, not {span}.", result.FailureMessage);
    }

    [Fact]
    public async Task Invalid_value_stops_the_host()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection([new("Auth:Session:TicketLifetime", "-00:00:01")]);
        builder.Services.AddWebsite();
        await using var app = builder.Build();

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync());

        Assert.Contains("TicketLifetime: must be between 00:00:00 and 1.00:00:00, not -00:00:01.", error.Message);
    }

    [Fact]
    public async Task Invalid_reload_is_logged_and_the_previous_values_stay()
    {
        var logs = new LogCollector();
        await using var host = await WebsiteTestHost.StartAsync(services: s => logs.AddTo(s));
        host.Auth.Add("before", CountingAuthSource.User()).Add("after", CountingAuthSource.User());
        await WhoAmIAsync(host, "before");

        // An appsettings edit with a negative duration. The options system throws out of the
        // change callback — in a running app that is the file watcher's thread, so nobody sees it.
        host.App.Configuration["Auth:Session:CacheDuration"] = "-00:00:01";
        var thrown = Record.Exception(() => ((IConfigurationRoot)host.App.Configuration).Reload());
        Assert.IsType<OptionsValidationException>(thrown?.GetBaseException());

        var rejected = Assert.Single(logs.WithEventId(1101));
        Assert.Equal(LogLevel.Error, rejected.Level);
        Assert.Contains("CacheDuration: must be between 00:00:00 and 1.00:00:00, not -00:00:01.", rejected.Message);

        // Authentication runs on, with the cache still on (60 s): a new token is looked up once.
        host.Auth.ResetCount();
        Assert.NotEqual("anonymous", await WhoAmIAsync(host, "after"));
        Assert.NotEqual("anonymous", await WhoAmIAsync(host, "after"));
        Assert.Equal(1, host.Auth.Lookups);

        // A valid edit applies again: the cache is turned off.
        host.App.Configuration["Auth:Session:CacheDuration"] = "00:00:00";
        ((IConfigurationRoot)host.App.Configuration).Reload();
        await WhoAmIAsync(host, "after");
        await WhoAmIAsync(host, "after");
        Assert.Equal(3, host.Auth.Lookups);
    }

    private static async Task<string> WhoAmIAsync(WebsiteTestHost host, string token)
    {
        using var response = await host.GetAsync("/api/whoami", token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }
}
