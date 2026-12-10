using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class PercentTests
{
    private static readonly CultureInfo EnUs = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo PlPl = CultureInfo.GetCultureInfo("pl-PL");
    private static readonly CultureInfo DeDe = CultureInfo.GetCultureInfo("de-DE");

    private const string Nbsp = " ";

    // ===== Creation and storage =====

    [Fact]
    public void Stores_percent_units()
    {
        var vat = new Percent(23.5m);

        Assert.Equal(23.5m, vat.Value);
        Assert.Equal(0.235m, vat.Ratio);
        Assert.Equal(235m, vat.PerMille);
        Assert.Equal(2350m, vat.BasisPoints);
        Assert.Equal(vat, Percent.Create(23.5m));
    }

    // Strings, not doubles: on .NET 11 (decimal)-3.2 is the exact binary value, -3.2000000000000002.
    [Theory]
    [InlineData("-3.2")]
    [InlineData("250")]
    [InlineData("-100")]
    [InlineData("1000000")]
    public void No_range_check(string text)
    {
        var value = decimal.Parse(text, CultureInfo.InvariantCulture);
        var percent = new Percent(value);
        Assert.Equal(value, percent.Value);
    }

    [Theory]
    [InlineData("12.34565", "12.3457")]     // half away from zero
    [InlineData("-12.34565", "-12.3457")]
    [InlineData("33.333333333333333333333333333", "33.3333")]
    [InlineData("23.5000", "23.5")]
    [InlineData("100.00", "100")]
    [InlineData("0.00004", "0")]
    [InlineData("-0.00004", "0")]
    public void Rounds_to_the_scale_and_drops_trailing_zeros(string input, string expected)
    {
        var percent = new Percent(decimal.Parse(input, CultureInfo.InvariantCulture));

        Assert.Equal(expected, percent.Value.ToString(CultureInfo.InvariantCulture));
        Assert.True(percent.Value.Scale <= Percent.Scale);
    }

    [Fact]
    public void Equal_values_with_different_scale_are_one_value()
    {
        Assert.Equal(new Percent(23.5m), new Percent(23.5000m));
        Assert.Equal(new Percent(23.5m).GetHashCode(), new Percent(23.50m).GetHashCode());
        Assert.Equal("23.5", JsonSerializer.Serialize(new Percent(23.5000m)));
    }

    [Fact]
    public void Storage_constants()
    {
        Assert.Equal(18, Percent.Precision);
        Assert.Equal(4, Percent.Scale);
    }

    // ===== Zero, default and absence =====

    [Fact]
    public void Default_is_zero()
    {
        Assert.Equal(Percent.Zero, default);
        Assert.True(default(Percent) == Percent.Zero);
        Assert.Equal(Percent.Zero, new Percent(0m));
        Assert.Equal(Percent.Zero, new Percent(0.0000m));
        Assert.Equal(Percent.Zero, new Percent(-0.00001m));   // rounds to zero, no negative zero
        Assert.Equal(Percent.Zero.GetHashCode(), new Percent(0.00m).GetHashCode());

        Assert.Equal(0m, default(Percent).Value);
        Assert.Equal(0m, default(Percent).Ratio);
        Assert.Equal(0m, default(Percent).BasisPoints);
        Assert.Equal("0%", default(Percent).ToString(EnUs));
    }

    [Fact]
    public void Of_and_AddTo_on_default()
    {
        Percent none = default;

        Assert.Equal(0m, none.Of(100m));
        Assert.Equal(100m, none.AddTo(100m));
        Assert.Equal(Price.Zero, none.Of(new Price(100m)));
        Assert.Equal(new Price(100m), none.AddTo(new Price(100m)));
        Assert.Equal(Money.Zero, none.Of(new Money(-100m)));
        Assert.Equal(new Money(-100m), none.AddTo(new Money(-100m)));
    }

    [Fact]
    public void Absence_is_a_nullable_percent()
    {
        // VAT-exempt ("zw.") has no rate at all; a 0 % rate is a rate.
        Percent? exempt = null;
        Percent? zeroRated = Percent.Zero;

        Assert.NotEqual(exempt, zeroRated);
        Assert.Null(exempt?.Of(100m));
        Assert.Equal(0m, zeroRated?.Of(100m));
    }

    // ===== Factories =====

    [Fact]
    public void Ratio_per_mille_and_basis_point_factories()
    {
        Assert.Equal(new Percent(23.5m), Percent.FromRatio(0.235m));
        Assert.Equal(new Percent(0.5m), Percent.FromPerMille(5m));
        Assert.Equal(new Percent(0.25m), Percent.FromBasisPoints(25m));
        Assert.Equal(new Percent(0.01m), Percent.FromBasisPoints(1m));
        Assert.Equal(new Percent(-1.5m), Percent.FromRatio(-0.015m));

        // Six decimals of the ratio survive, the seventh is rounded.
        Assert.Equal(12.3457m, Percent.FromRatio(0.123456789m).Value);
        Assert.Equal(25m, Percent.FromBasisPoints(25m).BasisPoints);
    }

    [Theory]
    [InlineData(80, 100, "25")]
    [InlineData(100, 80, "-20")]
    [InlineData(100, 100, "0")]
    [InlineData(3, 4, "33.3333")]
    [InlineData(-10, -5, "50")]           // a rise from a negative base is positive
    [InlineData(-10, -20, "-100")]
    [InlineData(10, -10, "-200")]
    public void Change(double from, double to, string expected)
    {
        Percent? change = Percent.Change((decimal)from, (decimal)to);

        Assert.True(change.HasValue);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), change.Value.Value);
    }

    [Fact]
    public void Change_from_zero_is_null_not_a_division_by_zero()
    {
        Assert.Null(Percent.Change(0m, 5m));
        Assert.Null(Percent.Change(0m, 0m));
        Assert.Null(Percent.Change(0m, -5m));
        Assert.Null(Percent.Change(new Price(0m), new Price(5m)));

        // A zero change from a real base is 0 %, not null.
        Assert.Equal(Percent.Zero, Percent.Change(5m, 5m));
    }

    [Theory]
    [InlineData(25, 200, "12.5")]
    [InlineData(1, 3, "33.3333")]
    [InlineData(0, 10, "0")]
    [InlineData(300, 100, "300")]
    [InlineData(-5, 10, "-50")]
    public void Share(double part, double whole, string expected)
        => Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Percent.Share((decimal)part, (decimal)whole)?.Value);

    [Fact]
    public void Share_of_zero_is_null()
    {
        Assert.Null(Percent.Share(5m, 0m));
        Assert.Null(Percent.Share(0m, 0m));

        // Nothing of something is 0 %, not null.
        Assert.Equal(Percent.Zero, Percent.Share(0m, 5m));
    }

    // ===== Of / AddTo =====

    [Fact]
    public void Of_and_AddTo_on_decimal()
    {
        var vat = new Percent(23m);

        Assert.Equal(23m, vat.Of(100m));
        Assert.Equal(123m, vat.AddTo(100m));
        Assert.Equal(22.9977m, vat.Of(99.99m));
        Assert.Equal(-23m, vat.Of(-100m));

        var discount = new Percent(-20m);
        Assert.Equal(80m, discount.AddTo(100m));
        Assert.Equal(-20m, discount.Of(100m));
        Assert.Equal(0m, Percent.Zero.Of(100m));
        Assert.Equal(100m, Percent.Zero.AddTo(100m));
    }

    [Fact]
    public void Of_and_AddTo_on_price()
    {
        var vat = new Percent(23m);

        Assert.Equal(new Price(23m), vat.Of(new Price(100m)));
        Assert.Equal(new Price(123m), vat.AddTo(new Price(100m)));
        Assert.Equal(new Price(80m), new Percent(-20m).AddTo(new Price(100m)));
        Assert.Equal(Price.Zero, new Percent(-100m).AddTo(new Price(100m)));
        Assert.Equal(Price.Zero, new Percent(-20m).Of(Price.Zero));
    }

    [Fact]
    public void Price_results_below_zero_throw_instead_of_making_a_negative_price()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new Percent(-20m).Of(new Price(100m)));
        Assert.Contains("Money", ex.Message);

        Assert.Throws<InvalidOperationException>(() => new Percent(-150m).AddTo(new Price(100m)));

        // The signed route.
        Assert.Equal(new Money(-20m), new Percent(-20m).Of((Money)new Price(100m)));
        Assert.Equal(new Money(-50m), new Percent(-150m).AddTo((Money)new Price(100m)));
    }

    [Fact]
    public void Of_and_AddTo_on_money()
    {
        Assert.Equal(new Money(-23m), new Percent(23m).Of(new Money(-100m)));
        Assert.Equal(new Money(-123m), new Percent(23m).AddTo(new Money(-100m)));
        Assert.Equal(new Money(10m), new Percent(10m).Of(new Money(100m)));
    }

    // ===== Parsing =====

    [Theory]
    [InlineData("23.5", "23.5")]
    [InlineData("23,5", "23.5")]
    [InlineData("23,5 %", "23.5")]
    [InlineData("23.5%", "23.5")]
    [InlineData("%23", "23")]
    [InlineData(" -3,2 % ", "-3.2")]
    [InlineData("+250 %", "250")]
    [InlineData("1 234,5 %", "1234.5")]
    [InlineData("1,234.5%", "1234.5")]
    [InlineData("−3,2 %", "-3.2")]           // sv-SE minus sign
    [InlineData("‎-3.2%", "-3.2")]                // he-IL sign with a directional mark
    [InlineData("0.235", "0.235")]                     // text is percent units, not a ratio
    [InlineData("12.34565", "12.3457")]
    public void TryCreate_accepts(string input, string expected)
    {
        Assert.True(Percent.TryCreate(input, out var percent));
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), percent.Value);
        Assert.True(Percent.IsValid(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("%")]
    [InlineData(" % ")]
    [InlineData("abc")]
    [InlineData("1e3")]
    [InlineData("23 %%")]
    [InlineData("2%3")]
    [InlineData("23 ‰")]
    [InlineData("--5")]
    public void TryCreate_rejects(string? input)
    {
        Assert.False(Percent.TryCreate(input, out var percent));
        Assert.Equal(Percent.Zero, percent);
        Assert.False(Percent.IsValid(input));
    }

    [Fact]
    public void Overlong_input_is_rejected()
    {
        Assert.False(Percent.TryCreate(new string('1', 65), out _));
        Assert.False(Percent.TryCreate(new string('1', 10_000), out _));
    }

    [Fact]
    public void Parsable_contract()
    {
        Assert.Equal(new Percent(23m), Percent.Parse("23 %", null));
        Assert.Throws<FormatException>(() => Percent.Parse("x", null));
        Assert.Throws<ArgumentNullException>(() => Percent.Parse((string)null!, null));
        Assert.True(Percent.TryParse("5", null, out var five));
        Assert.Equal(new Percent(5m), five);
        Assert.False(Percent.TryParse((string?)null, null, out _));
    }

    [Fact]
    public void Span_parsing()
    {
        var text = "rate: 23,5 %".AsSpan();

        Assert.True(Percent.TryParse(text[6..], null, out var rate));
        Assert.Equal(new Percent(23.5m), rate);
        Assert.Equal(new Percent(-1m), Percent.Parse("-1%".AsSpan(), null));
        Assert.False(Percent.TryParse(ReadOnlySpan<char>.Empty, null, out _));
        Assert.Throws<FormatException>(() => Percent.Parse("x".AsSpan(), null));
    }

    private static T ParseGeneric<T>(string s) where T : ISpanParsable<T> => T.Parse(s.AsSpan(), null);

    [Fact]
    public void Works_through_the_generic_parsing_interfaces()
        => Assert.Equal(new Percent(7m), ParseGeneric<Percent>("7%"));

    // ===== Formatting =====

    [Fact]
    public void Formats_with_the_culture_pattern_without_multiplying_by_100()
    {
        Assert.Equal("23%", new Percent(23m).ToString(EnUs));
        Assert.Equal("23.5%", new Percent(23.5m).ToString(EnUs));
        Assert.Equal("-3.2%", new Percent(-3.2m).ToString(EnUs));
        Assert.Equal("23%", new Percent(23m).ToString("P0", EnUs));
        Assert.Equal("23.50%", new Percent(23.5m).ToString("P2", EnUs));
        Assert.Equal("23.50" + Nbsp + "%", new Percent(23.5m).ToString("P", CultureInfo.InvariantCulture));   // PercentDecimalDigits = 2

        Assert.Equal("23,5" + Nbsp + "%", new Percent(23.5m).ToString(DeDe));
        Assert.Equal("-23,5" + Nbsp + "%", new Percent(-23.5m).ToString(DeDe));
    }

    [Fact]
    public void Polish_follows_the_runtime_culture_data()
    {
        // pl-PL in ICU/CLDR and in Windows NLS is "n%" (PercentPositivePattern 1): no space. The value
        // is formatted with whatever the NumberFormatInfo says; see the next test for the spaced form.
        var info = PlPl.NumberFormat;
        var space = info.PercentPositivePattern == 0 ? Nbsp : "";

        Assert.Equal("23" + space + "%", new Percent(23m).ToString(PlPl));
        Assert.Equal("23,5" + space + "%", new Percent(23.5m).ToString(PlPl));
    }

    [Fact]
    public void A_spaced_pattern_uses_a_no_break_space()
    {
        var polishTypography = (NumberFormatInfo)PlPl.NumberFormat.Clone();
        polishTypography.PercentPositivePattern = 0;   // "n %"
        polishTypography.PercentNegativePattern = 0;   // "-n %"

        Assert.Equal("23" + Nbsp + "%", new Percent(23m).ToString(polishTypography));
        Assert.Equal("+3,2" + Nbsp + "%", new Percent(3.2m).ToString("S", polishTypography));
        Assert.Equal("-3,2" + Nbsp + "%", new Percent(-3.2m).ToString("S", polishTypography));
        Assert.Equal("1" + Nbsp + "234,5" + Nbsp + "%", new Percent(1234.5m).ToString(polishTypography));
    }

    [Fact]
    public void Signed_format_for_changes()
    {
        Assert.Equal("+3.2%", new Percent(3.2m).ToString("S", EnUs));
        Assert.Equal("-3.2%", new Percent(-3.2m).ToString("S", EnUs));
        Assert.Equal("0%", Percent.Zero.ToString("S", EnUs));
        Assert.Equal("+3.25%", new Percent(3.25m).ToString("S", EnUs));
        Assert.Equal("+3.3%", new Percent(3.25m).ToString("S1", EnUs));
        Assert.Equal("+250%", new Percent(250m).ToString("s0", EnUs));

        // Rounds to zero: no sign either way.
        Assert.Equal("0.0%", new Percent(0.04m).ToString("S1", EnUs));
        Assert.Equal("0.0%", new Percent(-0.04m).ToString("S1", EnUs));
        Assert.Equal("0%", new Percent(-0.4m).ToString("P0", EnUs));
    }

    [Fact]
    public void Sign_goes_where_the_culture_puts_it()
    {
        var turkish = new NumberFormatInfo { PercentPositivePattern = 2, PercentNegativePattern = 2 };   // "%n", "-%n"
        Assert.Equal("%23", new Percent(23m).ToString(turkish));
        Assert.Equal("-%23", new Percent(-23m).ToString(turkish));
        Assert.Equal("+%23", new Percent(23m).ToString("S", turkish));

        var trailing = new NumberFormatInfo { PercentNegativePattern = 8, NegativeSign = "−" };   // "n %-"
        Assert.Equal("5" + Nbsp + "%−", new Percent(-5m).ToString(trailing));
    }

    [Fact]
    public void Rounding_is_half_away_from_zero()
    {
        Assert.Equal("3%", new Percent(2.5m).ToString("P0", EnUs));
        Assert.Equal("-3%", new Percent(-2.5m).ToString("P0", EnUs));
        Assert.Equal("12,345.5%", new Percent(12345.5m).ToString(EnUs));
    }

    [Theory]
    [InlineData("X")]
    [InlineData("G2")]
    [InlineData("P29")]
    [InlineData("P100")]
    [InlineData("N2")]
    [InlineData("S-1")]
    public void Unsupported_formats_throw(string format)
    {
        Assert.Throws<FormatException>(() => new Percent(1m).ToString(format, EnUs));
        Assert.Throws<FormatException>(() => default(Percent).ToString(format, EnUs));
    }

    [Fact]
    public void Interpolation_and_span_formatting()
    {
        var change = new Percent(-3.2m);

        Assert.Equal("move -3.2%", string.Create(EnUs, $"move {change}"));
        Assert.Equal("move -3.20%", string.Create(EnUs, $"move {change:S2}"));
        Assert.Equal("[0%]", string.Create(EnUs, $"[{default(Percent)}]"));

        Percent? none = null;
        Assert.Equal("[]", string.Create(EnUs, $"[{none}]"));   // null formats as nothing, as for any T?

        Span<char> small = stackalloc char[3];
        Assert.False(change.TryFormat(small, out var written, "G", EnUs));
        Assert.Equal(0, written);
    }

    [Fact]
    public void Formats_with_long_symbols()
    {
        var info = new NumberFormatInfo { PercentPositivePattern = 1, PercentSymbol = new string('%', 300) };
        Assert.Equal("5" + new string('%', 300), new Percent(5m).ToString(info));
    }

    // ===== Equality, ordering and arithmetic =====

    [Fact]
    public void Ordering_and_equality_are_by_value()
    {
        Percent[] values = [new(5m), default, new(-10m), new(250m)];
        Array.Sort(values);

        Assert.Equal(new Percent[] { new(-10m), Percent.Zero, new(5m), new(250m) }, values);
        Assert.True(new Percent(-10m) < default(Percent));
        Assert.True(new Percent(3m) < new Percent(3.0001m));
        Assert.True(new Percent(3m) >= new Percent(3.00m));
        Assert.True(new Percent(23m) == new Percent(23.0m));
        Assert.True(new Percent(1m) != Percent.Zero);
    }

    [Fact]
    public void Arithmetic_is_in_percentage_points()
    {
        Assert.Equal(new Percent(25m), new Percent(23m) + new Percent(2m));
        Assert.Equal(new Percent(1m), new Percent(23m) - new Percent(22m));
        Assert.Equal(new Percent(-3.2m), -new Percent(3.2m));

        Assert.Equal(new Percent(23m), new Percent(23m) + default(Percent));

        // Lifted on Percent?: null in, null out.
        Percent? none = null;
        Percent? vat = new Percent(23m);
        Assert.Null(vat + none);
        Assert.Null(-none);
        Assert.Equal(new Percent(24m), vat + new Percent(1m));
    }

    // ===== JSON =====

    [Fact]
    public void Json_is_a_number()
    {
        Assert.Equal("23.5", JsonSerializer.Serialize(new Percent(23.5m)));
        Assert.Equal("-3.2", JsonSerializer.Serialize(new Percent(-3.2m)));
        Assert.Equal("0", JsonSerializer.Serialize(Percent.Zero));
        Assert.Equal("0", JsonSerializer.Serialize(default(Percent)));
    }

    [Fact]
    public void Json_reads_numbers_and_percentage_text()
    {
        Assert.Equal(new Percent(23.5m), JsonSerializer.Deserialize<Percent>("23.5"));
        Assert.Equal(new Percent(23.5m), JsonSerializer.Deserialize<Percent>("23.50000"));
        Assert.Equal(new Percent(250m), JsonSerializer.Deserialize<Percent>("2.5e2"));
        Assert.Equal(new Percent(23.5m), JsonSerializer.Deserialize<Percent>("\"23,5 %\""));
        Assert.Equal(Percent.Zero, JsonSerializer.Deserialize<Percent>("0"));

        // Like Price and Money: null into a non-nullable Percent is Zero.
        Assert.Equal(Percent.Zero, JsonSerializer.Deserialize<Percent>("null"));
    }

    [Theory]
    [InlineData("true")]
    [InlineData("\"abc\"")]
    [InlineData("\"\"")]
    [InlineData("1e40")]
    [InlineData("{}")]
    [InlineData("[23.5]")]
    public void Json_rejects_what_is_not_a_percentage(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Percent>(json));

    [Fact]
    public void Json_rejects_an_oversized_string()
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Percent>("\"" + new string('1', 5000) + "\""));

    [Theory]
    [InlineData(23.5)]
    [InlineData(-3.2)]
    [InlineData(0.0001)]
    [InlineData(0)]
    public void Json_round_trips(double value)
    {
        var percent = new Percent((decimal)value);
        Assert.Equal(percent, JsonSerializer.Deserialize<Percent>(JsonSerializer.Serialize(percent)));
    }

    public static TheoryData<JsonSerializerOptions> JsonOptions => new()
    {
        JsonSerializerOptions.Default,
        new JsonSerializerOptions { Converters = { new ValueObjectJsonConverterFactory() } },
    };

    [Theory]
    [MemberData(nameof(JsonOptions))]
    public void Nullable_json_round_trips(JsonSerializerOptions options)
    {
        Assert.Equal("null", JsonSerializer.Serialize<Percent?>(null, options));
        Assert.Equal("23.5", JsonSerializer.Serialize<Percent?>(new Percent(23.5m), options));
        Assert.Equal("0", JsonSerializer.Serialize<Percent?>(Percent.Zero, options));

        Assert.Null(JsonSerializer.Deserialize<Percent?>("null", options));
        Assert.Equal(new Percent(23.5m), JsonSerializer.Deserialize<Percent?>("23.5", options));
        Assert.Equal(Percent.Zero, JsonSerializer.Deserialize<Percent?>("0", options));
        Assert.Equal(new Percent(23.5m), JsonSerializer.Deserialize<Percent?>("\"23,5 %\"", options));
    }

    private sealed record InvoiceLine(string Name, Percent? VatRate);

    [Theory]
    [MemberData(nameof(JsonOptions))]
    public void Json_keeps_exempt_apart_from_zero_rated(JsonSerializerOptions options)
    {
        var exempt = new InvoiceLine("medical", null);
        var zeroRated = new InvoiceLine("export", Percent.Zero);

        var exemptJson = JsonSerializer.Serialize(exempt, options);
        var zeroRatedJson = JsonSerializer.Serialize(zeroRated, options);

        Assert.Equal("""{"Name":"medical","VatRate":null}""", exemptJson);
        Assert.Equal("""{"Name":"export","VatRate":0}""", zeroRatedJson);
        Assert.Equal(exempt, JsonSerializer.Deserialize<InvoiceLine>(exemptJson, options));
        Assert.Equal(zeroRated, JsonSerializer.Deserialize<InvoiceLine>(zeroRatedJson, options));
    }

    private sealed record Rate(Percent Vat, Percent? Discount, string Name);

    [Fact]
    public void Json_inside_an_object()
    {
        var error = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Rate>("""{"Vat":{"nested":[1,2]},"Discount":null,"Name":"x"}"""));
        Assert.Equal("$.Vat", error.Path);

        var nulls = JsonSerializer.Deserialize<Rate>("""{"Vat":null,"Discount":null,"Name":"z"}""")!;
        Assert.Equal(Percent.Zero, nulls.Vat);
        Assert.Null(nulls.Discount);

        var json = JsonSerializer.Serialize(new Rate(new Percent(23m), new Percent(-5m), "y"));
        Assert.Equal("""{"Vat":23,"Discount":-5,"Name":"y"}""", json);
        Assert.Equal(new Rate(new Percent(23m), new Percent(-5m), "y"), JsonSerializer.Deserialize<Rate>(json));
    }

    // ===== TypeConverter =====

    [Fact]
    public void TypeConverter_round_trip()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Percent));
        Assert.IsType<PercentTypeConverter>(converter);

        Assert.Equal(new Percent(23.5m), converter.ConvertFromInvariantString("23.5"));
        Assert.Equal(new Percent(23.5m), converter.ConvertFrom(null, PlPl, "23,5 %"));

        Assert.Equal("23.5", converter.ConvertTo(null, EnUs, new Percent(23.5m), typeof(string)));
        Assert.Equal("23,5", converter.ConvertTo(null, PlPl, new Percent(23.5m), typeof(string)));
        Assert.Equal("-3,2", converter.ConvertTo(null, CultureInfo.GetCultureInfo("sv-SE"), new Percent(-3.2m), typeof(string)));
        Assert.Equal("0", converter.ConvertTo(null, PlPl, default(Percent), typeof(string)));

        foreach (var culture in new[] { EnUs, PlPl, DeDe, CultureInfo.GetCultureInfo("fa-IR"), CultureInfo.GetCultureInfo("sv-SE") })
        {
            var text = (string)converter.ConvertTo(null, culture, new Percent(-1234.5678m), typeof(string))!;
            Assert.Equal(new Percent(-1234.5678m), converter.ConvertFrom(null, culture, text));
        }
    }

    [Fact]
    public void TypeConverter_messages()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Percent));

        // Blank is not 0 %: like a decimal, a non-nullable Percent cannot be bound from nothing.
        Assert.Equal("Percent is required.", Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("")).Message);
        Assert.Equal("Percent is invalid.", Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("abc")).Message);
    }

    [Fact]
    public void Nullable_TypeConverter_maps_blank_to_null()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Percent?));
        Assert.IsType<NullableConverter>(converter);

        Assert.Null(converter.ConvertFrom(null, PlPl, ""));
        Assert.Equal(new Percent(23.5m), converter.ConvertFrom(null, PlPl, "23,5"));
        Assert.Equal(Percent.Zero, converter.ConvertFrom(null, PlPl, "0"));

        Assert.Equal(string.Empty, converter.ConvertTo(null, PlPl, null, typeof(string)));
        Assert.Equal("23,5", converter.ConvertTo(null, PlPl, (Percent?)new Percent(23.5m), typeof(string)));
        Assert.Equal("Percent is invalid.", Assert.Throws<FormatException>(() => converter.ConvertFrom(null, PlPl, "abc")).Message);
    }
}
