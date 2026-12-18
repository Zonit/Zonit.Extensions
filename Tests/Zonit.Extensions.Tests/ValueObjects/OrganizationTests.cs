using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class OrganizationTests
{
    private static readonly Guid Id = Guid.Parse("8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f");

    // ===== JSON =====

    [Fact]
    public void Json_round_trips_id_only_and_hydrated()
    {
        var idOnly = new Organization(Id);
        var hydrated = new Organization(Id, new Title("Acme Corp"), new UrlSlug("acme-corp"));

        Assert.Equal($"\"{Id}\"", JsonSerializer.Serialize(idOnly));
        Assert.Equal(idOnly, JsonSerializer.Deserialize<Organization>(JsonSerializer.Serialize(idOnly)));

        var back = JsonSerializer.Deserialize<Organization>(JsonSerializer.Serialize(hydrated));
        Assert.Equal(Id, back.Id);
        Assert.Equal("Acme Corp", back.Name.Value);
        Assert.Equal("acme-corp", back.Slug.Value);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    public void Json_null_and_blank_read_as_Empty(string json)
        => Assert.Equal(Organization.Empty, JsonSerializer.Deserialize<Organization>(json));

    [Theory]
    [InlineData("\"not-a-guid\"")]
    [InlineData("\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("""{"id":"not-a-guid"}""")]
    [InlineData("""{"id":7}""")]
    [InlineData("""{"id":"8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f","name":["Acme"]}""")]
    [InlineData("""{"id":"8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f","slug":{"value":"acme"}}""")]
    [InlineData("true")]
    public void Json_invalid_id_or_snapshot_throws_JsonException(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Organization>(json));

    [Fact]
    public void Json_name_read_from_storage_round_trips_past_Title_MaxLength()
    {
        var longName = new string('x', Title.MaxLength + 10);
        var value = new Organization(Id, Title.FromStorage(longName));

        var read = JsonSerializer.Deserialize<Organization>(JsonSerializer.Serialize(value));

        Assert.Equal(longName, read.Name.Value);
    }

    [Fact]
    public void ToString_without_a_name_is_the_id_alone()
        => Assert.Equal(Id.ToString(), new Organization(Id, Title.Empty, new UrlSlug("acme")).ToString());
}
