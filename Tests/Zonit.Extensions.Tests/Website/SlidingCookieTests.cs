using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// #29: the value format <c>value|last|first</c>, the renewal threshold and the limit counted from the first write.
/// </summary>
public class SlidingCookieTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(180);
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(395);

    private static string Stamped(string value, TimeSpan lastAgo, TimeSpan firstAgo)
        => SlidingCookie.Format(value, Now - lastAgo, Now - firstAgo);

    private static SlidingCookieWrite? Plan(string? raw, string value = "pl-pl", TimeSpan? renewAfter = null, TimeSpan? maxAge = null)
        => SlidingCookie.Plan(raw, value, Lifetime, renewAfter, maxAge ?? MaxAge, Now, StringComparison.OrdinalIgnoreCase);

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("pl-pl", "pl-pl")]
    [InlineData("pl-pl|1765368000|1765368000", "pl-pl")]
    [InlineData("a|b|1|2", "a|b")]
    [InlineData("pl-pl|x|1765368000", "pl-pl|x|1765368000")]
    [InlineData("pl-pl|1765368000", "pl-pl|1765368000")]
    [InlineData("pl-pl|-1|5", "pl-pl|-1|5")]
    [InlineData("pl-pl|99999999999999999999|1", "pl-pl|99999999999999999999|1")]
    public void ReadValue_strips_two_stamps_and_keeps_anything_else(string? raw, string expected)
        => Assert.Equal(expected, SlidingCookie.ReadValue(raw));

    [Fact]
    public void Format_writes_unix_seconds()
        => Assert.Equal($"dark|{Now.ToUnixTimeSeconds()}|{Now.ToUnixTimeSeconds() - 86400}", SlidingCookie.Format("dark", Now, Now.AddDays(-1)));

    [Fact]
    public void Absent_cookie_is_written_with_both_stamps_now()
    {
        var write = Plan(null)!.Value;

        Assert.Equal(SlidingCookie.Format("pl-pl", Now, Now), write.Text);
        Assert.Equal(Now + Lifetime, write.Expires);
    }

    [Fact]
    public void Unstamped_cookie_with_the_same_value_is_stamped_now()
    {
        var write = Plan("pl-pl")!.Value;

        Assert.Equal(SlidingCookie.Format("pl-pl", Now, Now), write.Text);
        Assert.Equal(Now + Lifetime, write.Expires);
    }

    [Fact]
    public void A_changed_value_starts_a_new_first_write()
    {
        var write = Plan(Stamped("en-us", TimeSpan.FromDays(1), TimeSpan.FromDays(300)))!.Value;

        Assert.Equal(SlidingCookie.Format("pl-pl", Now, Now), write.Text);
    }

    [Fact]
    public void A_fresh_cookie_is_not_written()
    {
        Assert.Null(Plan(Stamped("pl-pl", TimeSpan.FromDays(29), TimeSpan.FromDays(100))));
        Assert.Null(Plan(Stamped("PL-PL", TimeSpan.Zero, TimeSpan.Zero)));         // compared as asked
    }

    [Fact]
    public void A_cookie_past_the_threshold_is_renewed_keeping_its_first_write()
    {
        var write = Plan(Stamped("pl-pl", TimeSpan.FromDays(30), TimeSpan.FromDays(100)))!.Value;

        Assert.Equal(SlidingCookie.Format("pl-pl", Now, Now - TimeSpan.FromDays(100)), write.Text);
        Assert.Equal(Now + Lifetime, write.Expires);
    }

    [Fact]
    public void The_expiry_never_passes_the_limit()
    {
        var write = Plan(Stamped("pl-pl", TimeSpan.FromDays(40), TimeSpan.FromDays(390)))!.Value;

        Assert.Equal(Now + TimeSpan.FromDays(5), write.Expires);
    }

    [Fact]
    public void A_cookie_past_the_limit_is_left_to_expire()
        => Assert.Null(Plan(Stamped("pl-pl", TimeSpan.FromDays(40), TimeSpan.FromDays(395))));

    [Fact]
    public void Without_a_limit_renewal_continues()
    {
        var write = SlidingCookie.Plan(Stamped("pl-pl", TimeSpan.FromDays(40), TimeSpan.FromDays(4000)), "pl-pl",
            Lifetime, renewAfter: null, maxAge: null, Now)!.Value;

        Assert.Equal(Now + Lifetime, write.Expires);
    }

    [Fact]
    public void A_limit_shorter_than_the_lifetime_shortens_a_new_cookie()
        => Assert.Equal(Now + TimeSpan.FromDays(10), Plan(null, maxAge: TimeSpan.FromDays(10))!.Value.Expires);

    [Fact]
    public void Stamps_in_the_future_count_as_fresh()
        => Assert.Null(Plan(SlidingCookie.Format("pl-pl", Now.AddDays(5), Now.AddDays(5))));

    [Fact]
    public void The_default_threshold_is_a_sixth_of_the_lifetime()
    {
        Assert.Null(Plan(Stamped("pl-pl", TimeSpan.FromDays(30) - TimeSpan.FromSeconds(1), TimeSpan.FromDays(31))));
        Assert.NotNull(Plan(Stamped("pl-pl", TimeSpan.FromDays(30), TimeSpan.FromDays(31))));
    }

    [Fact]
    public void Invalid_timing_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SlidingCookie.Plan(null, "x", TimeSpan.Zero, null, null, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => SlidingCookie.Plan(null, "x", Lifetime, TimeSpan.FromDays(181), null, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => SlidingCookie.Plan(null, "x", Lifetime, TimeSpan.Zero, null, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => SlidingCookie.Plan(null, "x", Lifetime, null, TimeSpan.Zero, Now));
    }

    [Fact]
    public void Option_setters_reject_invalid_values()
    {
        var cultures = new SiteCultureOptions();
        Assert.Throws<ArgumentOutOfRangeException>(() => cultures.CookieLifetime = TimeSpan.Zero);
        Assert.Throws<ArgumentOutOfRangeException>(() => cultures.CookieRenewAfter = TimeSpan.FromSeconds(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => cultures.CookieMaxAge = TimeSpan.Zero);
        Assert.Throws<ArgumentException>(() => cultures.CookieName = " ");

        Assert.Equal("lang", cultures.CookieName);
        Assert.Equal(TimeSpan.FromDays(180), cultures.CookieLifetime);
        Assert.Null(cultures.CookieRenewAfter);
        Assert.Equal(TimeSpan.FromDays(395), cultures.CookieMaxAge);
        Assert.Equal(TimeSpan.FromDays(180), new AppearanceOptions().CookieLifetime);
    }
}
