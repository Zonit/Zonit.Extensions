namespace Zonit.Extensions.Text;


public static class Text
{
    public static TextCounter Count(string text)
        => new(text);

    public static TextAnalyzer Analyzer(string text)
        => new(text);
}
