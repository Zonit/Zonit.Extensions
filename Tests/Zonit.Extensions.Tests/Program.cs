namespace Zonit.Extensions.Tests;

/// <summary>
/// Entry point for checks that need a fresh process — globalization-invariant mode is fixed when
/// the runtime starts. The test runner never calls it; a test starts
/// <c>dotnet exec Zonit.Extensions.Tests.dll &lt;probe&gt;</c> with the environment it needs.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
        => args is [CultureInvariantProbe.Argument] ? CultureInvariantProbe.Run(Console.Out) : 0;
}
