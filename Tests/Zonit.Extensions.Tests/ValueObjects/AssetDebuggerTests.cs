using System.Diagnostics;
using System.Reflection;

namespace Zonit.Extensions.Tests.ValueObjects;

public class AssetDebuggerTests
{
    [Theory]
    [InlineData("_data")]
    [InlineData(nameof(Asset.Data))]
    [InlineData(nameof(Asset.Base64))]
    [InlineData(nameof(Asset.DataUrl))]
    public void Payload_members_are_hidden_from_the_debugger(string name)
    {
        var member = typeof(Asset).GetMember(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();

        var attribute = member.GetCustomAttribute<DebuggerBrowsableAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(DebuggerBrowsableState.Never, attribute.State);
    }
}
