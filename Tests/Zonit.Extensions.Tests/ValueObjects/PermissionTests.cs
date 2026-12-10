using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class PermissionTests
{
    // ===== Implies: the documented wildcard semantics =====

    [Theory]
    [InlineData("orders.*", "orders.read", true)]
    [InlineData("orders.*", "orders", true)]                 // a trailing * may match nothing
    [InlineData("orders.*", "orders.read.all", false)]       // ...but never more than one token
    [InlineData("orders.*.*", "orders.read.all", true)]
    [InlineData("orders.*.*", "orders", true)]
    [InlineData("orders.*.read", "orders.eu.read", true)]
    [InlineData("orders.*.read", "orders.eu.write", false)]
    [InlineData("orders.*.read", "orders", false)]           // a * in the middle must match a token
    [InlineData("orders.read", "orders.*", false)]           // wildcards are read on the granting side only
    [InlineData("orders.*", "orders.*", true)]
    [InlineData("*", "admin", true)]
    [InlineData("*", "admin.settings", false)]               // "*" is not a super-user grant
    [InlineData("admin", "admin.settings", false)]
    [InlineData("admin.*", "billing.read", false)]
    public void Implies_matches_one_token_per_wildcard(string granted, string required, bool expected)
        => Assert.Equal(expected, new Permission(granted).Implies(new Permission(required)));

    [Fact]
    public void Implies_with_empty_permissions()
    {
        Assert.True(new Permission("orders.read").Implies(Permission.Empty));
        Assert.False(Permission.Empty.Implies(new Permission("orders.read")));
        Assert.False(Permission.Empty.Implies(Permission.Empty));
    }

    // ===== JSON =====

    [Theory]
    [InlineData("orders.read")]
    [InlineData("orders.*")]
    [InlineData("admin")]
    public void Json_round_trips(string value)
    {
        var permission = new Permission(value);
        var json = JsonSerializer.Serialize(permission);

        Assert.Equal($"\"{value}\"", json);
        Assert.Equal(permission, JsonSerializer.Deserialize<Permission>(json));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    public void Json_null_and_blank_read_as_Empty(string json)
        => Assert.Equal(Permission.Empty, JsonSerializer.Deserialize<Permission>(json));

    [Theory]
    [InlineData("\"orders read\"")]
    [InlineData("\"orders..read\"")]
    [InlineData("\"orders.re*d\"")]
    [InlineData("\"orders!\"")]
    public void Json_invalid_value_throws_JsonException(string json)
    {
        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Permission>(json));
        Assert.IsType<ArgumentException>(error.InnerException, exactMatch: false);
    }

    [Fact]
    public void Json_over_MaxLength_throws_JsonException()
        => Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Permission>($"\"{new string('a', Permission.MaxLength + 1)}\""));

    [Theory]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("{}")]
    [InlineData("[\"orders.read\"]")]
    public void Json_non_string_token_throws_JsonException(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Permission>(json));

    private sealed record Grant(Permission Permission, string Note);

    [Fact]
    public void Json_error_names_the_property()
    {
        var error = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Grant>("""{"Permission":"Orders Read","Note":"x"}"""));

        Assert.Equal("$.Permission", error.Path);
    }
}
