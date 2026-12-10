using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class ProjectTests
{
    private static readonly Guid Id = Guid.Parse("8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f");

    // ===== JSON =====

    [Fact]
    public void Json_round_trips_id_only_and_hydrated()
    {
        var idOnly = new Project(Id);
        var hydrated = new Project(Id, new Title("Acme Corp"), new UrlSlug("acme-corp"));

        Assert.Equal($"\"{Id}\"", JsonSerializer.Serialize(idOnly));
        Assert.Equal(idOnly, JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(idOnly)));

        var back = JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(hydrated));
        Assert.Equal(Id, back.Id);
        Assert.Equal("Acme Corp", back.Name.Value);
        Assert.Equal("acme-corp", back.Slug.Value);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    public void Json_null_and_blank_read_as_Empty(string json)
        => Assert.Equal(Project.Empty, JsonSerializer.Deserialize<Project>(json));

    [Theory]
    [InlineData("\"not-a-guid\"")]
    [InlineData("\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("""{"id":"not-a-guid"}""")]
    [InlineData("""{"id":7}""")]
    [InlineData("""{"id":"8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f","name":["Acme"]}""")]
    [InlineData("""{"id":"8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f","slug":{"value":"acme"}}""")]
    [InlineData("true")]
    public void Json_invalid_id_or_snapshot_throws_JsonException(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Project>(json));

    [Fact]
    public void Json_name_over_Title_MaxLength_throws_JsonException()
    {
        var json = $$"""{"id":"{{Id}}","name":"{{new string('x', Title.MaxLength + 1)}}"}""";

        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Project>(json));
        Assert.IsType<ArgumentException>(error.InnerException, exactMatch: false);
    }
}
