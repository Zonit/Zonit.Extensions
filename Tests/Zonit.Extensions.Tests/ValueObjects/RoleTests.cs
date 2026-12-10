using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class RoleTests
{
    // ===== JSON =====

    [Theory]
    [InlineData("admin")]
    [InlineData("support-l2")]
    [InlineData("billing_ro")]
    public void Json_round_trips(string value)
    {
        var role = new Role(value);
        var json = JsonSerializer.Serialize(role);

        Assert.Equal($"\"{value}\"", json);
        Assert.Equal(role, JsonSerializer.Deserialize<Role>(json));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    [InlineData("\"  \"")]
    public void Json_null_and_blank_read_as_Empty(string json)
        => Assert.Equal(Role.Empty, JsonSerializer.Deserialize<Role>(json));

    [Theory]
    [InlineData("\"-admin\"")]
    [InlineData("\"admin!\"")]
    [InlineData("\"super admin\"")]
    [InlineData("\"orders.read\"")]
    public void Json_invalid_value_throws_JsonException(string json)
    {
        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Role>(json));
        Assert.IsType<ArgumentException>(error.InnerException, exactMatch: false);
    }

    [Fact]
    public void Json_over_MaxLength_throws_JsonException()
        => Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Role>($"\"{new string('a', Role.MaxLength + 1)}\""));

    [Theory]
    [InlineData("1")]
    [InlineData("false")]
    [InlineData("{\"name\":\"admin\"}")]
    [InlineData("[]")]
    public void Json_non_string_token_throws_JsonException(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Role>(json));
}
