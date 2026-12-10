using System.ComponentModel;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions.Tests.Converters;

public class ValueObjectTypeConverterTests
{
    // Input, then the text ConvertTo writes back: the value object's own ToString(), which is its Value.
    [Theory]
    [InlineData(typeof(Title), "  Hello   world ", "Hello world")]
    [InlineData(typeof(Description), "A short description", "A short description")]
    [InlineData(typeof(Content), "Body", "Body")]
    [InlineData(typeof(Slug), "my-slug", "my-slug")]
    [InlineData(typeof(UrlSlug), "Zażółć Gęślą", "zazolc-gesla")]
    [InlineData(typeof(Url), "https://Example.com/A", "https://example.com/A")]
    [InlineData(typeof(UrlPath), "/a/b", "/a/b")]
    [InlineData(typeof(Currency), "pln", "PLN")]
    [InlineData(typeof(Country), "pl", "PL")]
    [InlineData(typeof(Culture), "pl-pl", "pl-PL")]
    [InlineData(typeof(Role), "admin", "admin")]
    [InlineData(typeof(IpAddress), "127.0.0.1", "127.0.0.1")]
    [InlineData(typeof(UserAgent), "Mozilla/5.0", "Mozilla/5.0")]
    [InlineData(typeof(Zone), "UTC", "UTC")]
    public void Converts_from_and_back_to_string(Type type, string input, string expected)
    {
        var converter = TypeDescriptor.GetConverter(type);

        var value = converter.ConvertFromInvariantString(input);

        Assert.IsType(type, value);
        Assert.Equal(expected, converter.ConvertToInvariantString(value));
    }

    [Theory]
    [InlineData(typeof(Title), "", "Title is required.")]
    [InlineData(typeof(Description), "   ", "Description is required.")]
    [InlineData(typeof(Currency), "XYZ", "Currency is invalid.")]
    [InlineData(typeof(Country), "PLN", "Country cannot exceed 2 characters.")]
    [InlineData(typeof(UrlPath), "", "UrlPath is required.")]
    public void Rejected_input_throws_FormatException_with_the_message(Type type, string input, string message)
    {
        var converter = TypeDescriptor.GetConverter(type);

        var error = Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(input));

        Assert.Equal(message, error.Message);
    }

    [Fact]
    public void The_length_message_uses_MinLength_and_MaxLength()
    {
        var converter = new ValueObjectTypeConverter<Title>();

        var error = Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(new string('x', Title.MaxLength + 1)));

        Assert.Equal($"Title cannot exceed {Title.MaxLength} characters.", error.Message);
    }

    [Fact]
    public void ConvertTo_string_of_another_type_falls_back_to_the_base_converter()
    {
        var converter = new ValueObjectTypeConverter<Title>();

        Assert.Equal("42", converter.ConvertTo(null, null, 42, typeof(string)));
    }
}
