using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Cultures;

namespace Zonit.Extensions.Tests.Cultures;

public class LanguageRegistryTests
{
    private static ILanguageProvider Languages()
        => new ServiceCollection().AddCulturesExtension().BuildServiceProvider().GetRequiredService<ILanguageProvider>();

    [Theory]
    [InlineData("uk-ua", "Ukrainian")]
    [InlineData("pt-br", "Portuguese")]
    public void A_tag_without_a_built_in_is_not_reported_as_another_language(string code, string englishStart)
    {
        var model = Languages().GetByCode(code);

        Assert.Equal(code, model.Code);
        Assert.StartsWith(englishStart, model.EnglishName);
        Assert.Contains("(", model.EnglishName); // the region is named: "Portuguese (Brazil)", not "Portuguese"
        Assert.False(Languages().TryGetByCode(code, out _));
    }

    [Fact]
    public void Arabic_is_right_to_left()
        => Assert.True(Languages().GetByCode("ar-sa").IsRightToLeft);

    [Theory]
    [InlineData("pl-pl", "polski")]
    [InlineData("de-de", "Deutsch")]
    [InlineData("fr-fr", "français")]
    public void Built_ins_carry_their_endonym(string code, string native)
        => Assert.Equal(native, Languages().GetByCode(code).NativeName);

    [Fact]
    public void Every_built_in_has_a_native_name_of_its_own()
    {
        var languages = Languages();
        string[] codes = ["ar-sa", "bn-bd", "bg-bg", "cs-cz", "da-dk", "nl-nl", "et-ee", "fi-fi", "fr-fr", "de-de", "el-gr", "hu-hu",
            "it-it", "lv-lv", "lt-lt", "mt-mt", "no-no", "pl-pl", "pt-pt", "ro-ro", "ru-ru", "sk-sk", "es-es", "sv-se"];

        foreach (var code in codes)
        {
            var model = languages.GetByCode(code);
            Assert.Equal(code, model.Code);
            Assert.NotEqual(model.EnglishName, model.NativeName);
        }
    }

    [Fact]
    public void Garbage_falls_back_to_the_default_model()
        => Assert.Equal("en-us", Languages().GetByCode("not a culture!").Code);
}
