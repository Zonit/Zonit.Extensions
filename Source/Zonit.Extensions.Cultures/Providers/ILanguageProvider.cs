namespace Zonit.Extensions.Cultures;

/// <summary>Language metadata (names, flag, text direction) for culture tags.</summary>
public interface ILanguageProvider
{
    /// <summary>
    /// The built-in model for <paramref name="culture"/>; for a valid tag without one (<c>uk-ua</c>,
    /// <c>pt-br</c>) a model described from the culture data, with no flag; for blank or invalid
    /// input the default (<c>en-us</c>) model.
    /// </summary>
    LanguageModel GetByCode(string culture);

    /// <summary>The built-in model whose code or alias is exactly <paramref name="culture"/>.</summary>
    bool TryGetByCode(string culture, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out LanguageModel? model);
}
