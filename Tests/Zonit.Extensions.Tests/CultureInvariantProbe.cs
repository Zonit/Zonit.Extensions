using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions.Tests;

/// <summary>
/// Exercises <see cref="Culture"/> in a process started under globalization-invariant mode
/// (see <c>CultureTests.Behaves_under_globalization_invariant_mode</c>) and prints one
/// <c>key=value</c> line per check.
/// </summary>
internal static class CultureInvariantProbe
{
    public const string Argument = "--culture-invariant-probe";

    public static int Run(TextWriter output)
    {
        try
        {
            output.WriteLine($"invariant-mode={IsInvariantMode()}");
            output.WriteLine($"default={Culture.Default.Value}");

            foreach (var name in new[] { "en-US", "pl-PL", "de-DE", "fr-FR", "es-ES", "en-GB", "uk-UA", "cs-CZ", "pl-pl", "not a culture", "1234" })
            {
                if (!Culture.TryCreate(name, out var culture))
                {
                    output.WriteLine($"create:{name}=False");
                    continue;
                }

                output.WriteLine(
                    $"create:{name}=True|{culture.Value}|{culture.LanguageCode}|{culture.Country.Value}|" +
                    $"{culture.NativeName ?? "null"}|{ReferenceEquals(culture.ToCultureInfo(), CultureInfo.InvariantCulture)}");
            }

            output.WriteLine($"implicit:not a culture={((Culture)"not a culture").Value}");

            var pl = new Culture("pl-PL");
            output.WriteLine($"json-round-trip={JsonSerializer.Deserialize<Culture>(JsonSerializer.Serialize(pl)) == pl}");
            output.WriteLine($"type-converter={TypeDescriptor.GetConverter(typeof(Culture)).ConvertFromInvariantString("de-de")}");
            return 0;
        }
        catch (Exception ex)
        {
            output.WriteLine($"exception={ex}");
            return 1;
        }
    }

    private static bool IsInvariantMode()
    {
        try
        {
            return CultureInfo.GetCultureInfo("pl-PL").EnglishName == CultureInfo.InvariantCulture.EnglishName;
        }
        catch (CultureNotFoundException)
        {
            return true;
        }
    }
}
