namespace Zonit.Extensions.Tests.Infrastructure;

internal static class Eventually
{
    /// <summary>Waits up to ten seconds for <paramref name="condition"/>.</summary>
    public static async Task Holds(Func<bool> condition)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }
}
