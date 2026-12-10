using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class CredentialTests
{
    // ===== JSON =====

    [Theory]
    [InlineData("jane@example.com")]
    [InlineData("+48123456789")]
    [InlineData("jane.doe")]
    [InlineData("8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f")]
    public void Json_round_trips(string value)
    {
        var credential = new Credential(value);
        var json = JsonSerializer.Serialize(credential);

        Assert.Equal(credential, JsonSerializer.Deserialize<Credential>(json));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    [InlineData("\" \"")]
    public void Json_null_and_blank_read_as_Empty(string json)
        => Assert.Equal(Credential.Empty, JsonSerializer.Deserialize<Credential>(json));

    [Theory]
    [InlineData("\"!!!\"")]
    [InlineData("\"a b\"")]
    [InlineData("\"x\"")]
    public void Json_invalid_value_throws_JsonException(string json)
    {
        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Credential>(json));
        Assert.IsType<ArgumentException>(error.InnerException, exactMatch: false);
    }

    [Fact]
    public void Json_over_MaxLength_throws_JsonException()
        => Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Credential>($"\"{new string('a', Credential.MaxLength + 1)}\""));

    [Theory]
    [InlineData("48123456789")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void Json_non_string_token_throws_JsonException(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Credential>(json));
}
