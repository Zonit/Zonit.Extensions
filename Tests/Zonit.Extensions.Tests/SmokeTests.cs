namespace Zonit.Extensions.Tests;

/// <summary>Proves the test project builds and runs against the net10.0 packages.</summary>
public class SmokeTests
{
    [Fact]
    public void Currency_round_trips_through_its_code()
    {
        var currency = new Currency("PLN");

        Assert.Equal("PLN", currency.Code);
        Assert.Equal(currency, Currency.Parse("pln", null));
    }

    [Fact]
    public void Runs_on_net10()
        => Assert.Equal(10, Environment.Version.Major);
}
