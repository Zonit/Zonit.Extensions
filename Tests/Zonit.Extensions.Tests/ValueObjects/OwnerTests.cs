using System.ComponentModel;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class OwnerTests
{
    private static readonly Guid Id = Guid.Parse("8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f");

    [Fact]
    public void Default_is_Empty()
    {
        Assert.Equal(Owner.Empty, default);
        Assert.False(Owner.Empty.HasValue);
        Assert.Equal(OwnerKind.None, Owner.Empty.Kind);
        Assert.Equal(string.Empty, Owner.Empty.ToString());
    }

    [Theory]
    [InlineData(OwnerKind.User, "user:8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f")]
    [InlineData(OwnerKind.Organization, "organization:8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f")]
    [InlineData(OwnerKind.Project, "project:8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f")]
    public void Text_form_round_trips(OwnerKind kind, string text)
    {
        var owner = new Owner(kind, Id);

        Assert.Equal(text, owner.ToString());
        Assert.Equal(owner, Owner.Parse(text, null));
        Assert.Equal(owner, Owner.Parse(text.ToUpperInvariant().Replace("8C7D", "8c7d"), null));
        Assert.Equal(text, $"{owner}");
    }

    [Theory]
    [InlineData("user")]
    [InlineData("user:")]
    [InlineData("team:8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f")]
    [InlineData("user:00000000-0000-0000-0000-000000000000")]
    [InlineData("user:not-a-guid")]
    [InlineData(":8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f")]
    public void Malformed_text_is_rejected(string text)
    {
        Assert.False(Owner.TryParse(text, null, out var owner));
        Assert.Equal(Owner.Empty, owner);
        Assert.Equal(Owner.Empty, Owner.FromStorage(text));
    }

    [Fact]
    public void The_kinds_are_told_apart()
    {
        Assert.NotEqual(Owner.User(Id), Owner.Organization(Id));
        Assert.True(Owner.User(Id).IsUser);
        Assert.True(Owner.Organization(Id).IsOrganization);
        Assert.True(Owner.Project(Id).IsProject);
    }

    [Fact]
    public void Construction_rejects_none_and_an_empty_id()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Owner(OwnerKind.None, Id));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Owner((OwnerKind)9, Id));
        Assert.Throws<ArgumentException>(() => Owner.User(Guid.Empty));
        Assert.Equal(Owner.Empty, new Owner(OwnerKind.None, Guid.Empty));
    }

    [Fact]
    public void The_identity_value_objects_convert()
    {
        Assert.Equal(Owner.User(Id), (Owner)new Identity(Id));
        Assert.Equal(Owner.Organization(Id), (Owner)new Organization(Id));
        Assert.Equal(Owner.Project(Id), (Owner)new Project(Id));
        Assert.Equal(Owner.Empty, (Owner)Identity.Empty);
    }

    [Fact]
    public void Stored_columns_never_throw()
    {
        Assert.Equal(Owner.Project(Id), Owner.FromStorage(OwnerKind.Project, Id));
        Assert.Equal(Owner.Empty, Owner.FromStorage(OwnerKind.None, Id));
        Assert.Equal(Owner.Empty, Owner.FromStorage((OwnerKind)42, Id));
        Assert.Equal(Owner.Empty, Owner.FromStorage(OwnerKind.User, Guid.Empty));
    }

    [Fact]
    public void Json_uses_the_text_form()
    {
        var owner = Owner.Organization(Id);

        Assert.Equal("\"organization:8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f\"", JsonSerializer.Serialize(owner));
        Assert.Equal(owner, JsonSerializer.Deserialize<Owner>(JsonSerializer.Serialize(owner)));
        Assert.Equal("null", JsonSerializer.Serialize(Owner.Empty));
        Assert.Equal(Owner.Empty, JsonSerializer.Deserialize<Owner>("null"));
        Assert.Equal(Owner.Empty, JsonSerializer.Deserialize<Owner>("\"\""));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Owner>("\"team:x\""));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Owner>("42"));
    }

    [Fact]
    public void TypeConverter_binds_the_text_form()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Owner));

        Assert.Equal(Owner.User(Id), converter.ConvertFromInvariantString("user:" + Id));
    }
}
