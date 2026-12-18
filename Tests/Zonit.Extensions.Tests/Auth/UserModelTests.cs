using Zonit.Extensions.Auth;

namespace Zonit.Extensions.Tests.Auth;

public class UserModelTests
{
    [Theory]
    [InlineData(null, null, null)]
    [InlineData(" ", "", null)]
    [InlineData("Jane", null, "Jane")]
    [InlineData(null, "Doe", "Doe")]
    [InlineData(" Jane ", "Doe", "Jane Doe")]
    public void FullName_has_no_stray_spaces(string? first, string? last, string? expected)
        => Assert.Equal(expected, new UserModel { FirstName = first, LastName = last }.FullName);
}
