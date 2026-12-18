namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>Every string-backed value object reads a stored value without throwing.</summary>
public class FromStorageTests
{
    private const string Garbage = "\u0000 not valid for anything !!! \u0001";

    [Fact]
    public void Invalid_or_missing_stored_text_reads_as_Empty()
    {
        foreach (var value in new string?[] { null, "", "   ", Garbage, new string('x', 5000) })
        {
            Assert.Equal(Role.Empty, Role.FromStorage(value));
            Assert.Equal(Permission.Empty, Permission.FromStorage(value));
            Assert.Equal(Credential.Empty, Credential.FromStorage(value));
            Assert.Equal(Culture.Empty, Culture.FromStorage(value));
            Assert.Equal(Country.Empty, Country.FromStorage(value));
            Assert.Equal(Zone.Empty, Zone.FromStorage(value));
            Assert.Equal(IpAddress.Empty, IpAddress.FromStorage(value));
            Assert.Equal(UrlPath.Empty, UrlPath.FromStorage(value is null or "" or "   " ? value : Garbage));
        }
    }

    [Fact]
    public void Valid_stored_text_reads_as_the_value()
    {
        Assert.Equal(new Role("admin"), Role.FromStorage("admin"));
        Assert.Equal(new Permission("orders.read"), Permission.FromStorage("orders.read"));
        Assert.Equal("jane@example.com", Credential.FromStorage("jane@example.com").Value);
        Assert.Equal((Culture)"pl-PL", Culture.FromStorage("pl-PL"));
        Assert.Equal("PL", Country.FromStorage("PL").Code);
        Assert.Equal("my-article", UrlSlug.FromStorage("my-article").Value);
        Assert.Equal("my-article", Slug.FromStorage("my-article").Value);
        Assert.Equal("/news/x", UrlPath.FromStorage("/news/x").Value);
        Assert.Equal("body", Content.FromStorage("body").Value);
        Assert.Equal("Europe/Warsaw", Zone.FromStorage("Europe/Warsaw").Value);
        Assert.Equal("10.0.0.1", IpAddress.FromStorage("10.0.0.1").ToString());
        Assert.True(UserAgent.FromStorage("Mozilla/5.0 (Windows NT 10.0)").HasValue);
    }
}
