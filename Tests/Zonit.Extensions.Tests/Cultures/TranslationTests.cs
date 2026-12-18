using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Cultures;
using Zonit.Extensions.Cultures.Models;
using Zonit.Extensions.Cultures.Repositories;

namespace Zonit.Extensions.Tests.Cultures;

public class TranslationTests
{
    private static IServiceProvider Scope(Action<Zonit.Extensions.Cultures.Options.CultureOption>? options = null)
    {
        var services = new ServiceCollection();
        services.AddCulturesExtension(options);
        return services.BuildServiceProvider().CreateScope().ServiceProvider;
    }

    [Fact]
    public void Arguments_are_formatted_with_the_scope_culture_not_the_thread_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var scope = Scope();
            scope.GetRequiredService<ICultureManager>().SetCulture((Culture)"pl-PL");

            var text = scope.GetRequiredService<ICultureProvider>().Translate("{0:N1}", 1.5m);

            Assert.Equal("1,5", text.Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void The_first_miss_records_its_culture()
    {
        var scope = Scope(o => o.TrackMissingTranslations = true);
        scope.GetRequiredService<ICultureManager>().SetCulture((Culture)"pl-PL");
        var key = "Never translated " + Guid.NewGuid();

        scope.GetRequiredService<ICultureProvider>().Translate(key);

        Assert.True(scope.GetRequiredService<MissingTranslationRepository>().TryGet(key, out var missing));
        Assert.NotNull(missing.GetTranslate("pl-pl"));
    }
}
