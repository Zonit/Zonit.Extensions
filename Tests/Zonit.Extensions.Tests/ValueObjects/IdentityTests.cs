using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class IdentityTests
{
    private static readonly Guid Id = Guid.Parse("8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f");

    // ===== JSON =====

    [Fact]
    public void Json_round_trips_id_only_and_hydrated()
    {
        var idOnly = new Identity(Id);
        var hydrated = new Identity(Id, new Title("Jane Doe"), [new Role("admin")], [new Permission("orders.*")]);

        Assert.Equal($"\"{Id}\"", JsonSerializer.Serialize(idOnly));
        Assert.Equal(idOnly, JsonSerializer.Deserialize<Identity>(JsonSerializer.Serialize(idOnly)));

        var back = JsonSerializer.Deserialize<Identity>(JsonSerializer.Serialize(hydrated));
        Assert.Equal(Id, back.Id);
        Assert.Equal("Jane Doe", back.Name.Value);
        Assert.Equal(new[] { new Role("admin") }, back.Roles.ToArray());
        Assert.Equal(new[] { new Permission("orders.*") }, back.Permissions.ToArray());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    public void Json_null_and_blank_read_as_Empty(string json)
        => Assert.Equal(Identity.Empty, JsonSerializer.Deserialize<Identity>(json));

    [Theory]
    [InlineData("\"not-a-guid\"")]
    [InlineData("\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("""{"id":"not-a-guid"}""")]
    [InlineData("""{"id":42}""")]
    [InlineData("""{"id":null}""")]
    [InlineData("""{"id":"8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f","name":42}""")]
    [InlineData("""{"id":"8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f","name":{"first":"Jane"}}""")]
    [InlineData("42")]
    [InlineData("[]")]
    public void Json_invalid_id_or_name_throws_JsonException(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Identity>(json));

    [Fact]
    public void Json_name_read_from_storage_round_trips_past_Title_MaxLength()
    {
        var longName = new string('x', Title.MaxLength + 10);
        var value = new Identity(Id, Title.FromStorage(longName), [], []);

        var read = JsonSerializer.Deserialize<Identity>(JsonSerializer.Serialize(value));

        Assert.Equal(longName, read.Name.Value);
    }

    [Fact]
    public void Json_blank_name_reads_as_no_name()
    {
        var identity = JsonSerializer.Deserialize<Identity>($$"""{"id":"{{Id}}","name":"  "}""");

        Assert.Equal(Id, identity.Id);
        Assert.False(identity.Name.HasValue);
    }

    [Fact]
    public void Json_invalid_roles_and_permissions_are_skipped_and_nested_values_stepped_over()
    {
        var json = $$"""
            {
              "id": "{{Id}}",
              "roles": ["admin", "Not A Role", {"name":"x"}, ["y"], 5, "support"],
              "permissions": {"orders.read": true},
              "after": "kept in step"
            }
            """;

        var identity = JsonSerializer.Deserialize<Identity>(json);

        Assert.Equal(Id, identity.Id);
        Assert.Equal(new[] { new Role("admin"), new Role("support") }, identity.Roles.ToArray());
        Assert.Empty(identity.Permissions);
    }

    private sealed record Envelope(Identity Owner, string After);

    [Fact]
    public void Json_object_where_a_list_belongs_does_not_desynchronise_the_reader()
    {
        var json = $$"""{"Owner":{"id":"{{Id}}","permissions":{"a":["b"]},"roles":"admin"},"After":"ok"}""";

        var envelope = JsonSerializer.Deserialize<Envelope>(json)!;

        Assert.Equal(Id, envelope.Owner.Id);
        Assert.Equal("ok", envelope.After);
    }

    [Fact]
    public void ToString_without_a_name_is_the_id_alone()
        => Assert.Equal(Id.ToString(), new Identity(Id, Title.Empty, [new Role("admin")], []).ToString());
}
