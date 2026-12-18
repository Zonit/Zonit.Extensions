using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// A country, identified by its ISO 3166-1 alpha-2 code (<c>"PL"</c>, <c>"DE"</c>, <c>"US"</c>).
/// </summary>
/// <remarks>
/// <para>Only the two-letter code is stored. Everything else — <see cref="Alpha3"/>,
/// <see cref="NumericCode"/>, <see cref="Name"/>, <see cref="Currency"/>, <see cref="CallingCode"/>,
/// <see cref="IsEuMember"/> — is read from a table compiled into this assembly, so it works the same
/// under globalization-invariant mode (no <c>RegionInfo</c>/<c>CultureInfo</c> at runtime).</para>
///
/// <para>Validated against the 249 officially assigned ISO 3166-1 codes plus <c>XK</c> (Kosovo:
/// user-assigned in ISO 3166, used by the EU, geo-IP databases and payment providers). Anything else —
/// <c>"UK"</c> (the code is <c>GB</c>), <c>"EU"</c>, Cloudflare's <c>"XX"</c>/<c>"T1"</c> — is rejected.
/// Input is trimmed and upper-cased, so <c>" pl "</c> is <c>PL</c>.</para>
///
/// <para>Reference data is as of December 2026. See each property for the exact convention.</para>
/// </remarks>
[TypeConverter(typeof(ValueObjectTypeConverter<Country>))]
[JsonConverter(typeof(CountryJsonConverter))]
public readonly struct Country : IEquatable<Country>, IComparable<Country>, IParsable<Country>, ISpanParsable<Country>
{
    /// <summary>Length of an ISO 3166-1 alpha-2 code.</summary>
    public const int MinLength = 2;

    /// <summary>Length of an ISO 3166-1 alpha-2 code — the right <c>char(2)</c> column size.</summary>
    public const int MaxLength = 2;

    /// <summary>
    /// Empty country. Equivalent to <c>default(Country)</c>.
    /// </summary>
    public static readonly Country Empty = default;

    // One shared, immutable row per code: the struct is a single reference, equality is reference
    // equality, and every property is a field read.
    private readonly Row? _row;

    /// <summary>
    /// Creates a country from its ISO 3166-1 alpha-2 code.
    /// </summary>
    /// <param name="code">Two-letter code, case-insensitive; surrounding whitespace is ignored.</param>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> is blank or not an assigned code.</exception>
    public Country(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        if (!TryFind(code, out var row))
            throw new ArgumentException($"'{code}' is not an ISO 3166-1 alpha-2 country code.", nameof(code));

        _row = row;
    }

    private Country(Row row) => _row = row;

    /// <summary>
    /// ISO 3166-1 alpha-2 code, upper-case (<c>"PL"</c>). Empty string for <see cref="Empty"/>.
    /// </summary>
    public string Code => _row?.Code ?? string.Empty;

    /// <summary>
    /// Alias for <see cref="Code"/>, for consistency with the other value objects.
    /// </summary>
    public string Value => Code;

    /// <summary>
    /// True for any valid country; false only for <see cref="Empty"/>.
    /// </summary>
    public bool HasValue => _row is not null;

    /// <summary>
    /// ISO 3166-1 alpha-3 code (<c>"POL"</c>). For <c>XK</c> this is <c>"XKX"</c> — Kosovo has no
    /// official alpha-3; <c>XKX</c> is the user-assigned code the European Commission and the World Bank
    /// use (ICU/CLDR say <c>XKK</c>, Windows <c>XKS</c>, ICAO travel documents <c>RKS</c>).
    /// Empty string for <see cref="Empty"/>.
    /// </summary>
    public string Alpha3 => _row?.Alpha3 ?? string.Empty;

    /// <summary>
    /// ISO 3166-1 numeric code as three digits with leading zeros (<c>"616"</c>, <c>"004"</c> for
    /// Afghanistan) — a string, because the leading zeros are part of the code. Empty string for
    /// <c>XK</c>, which has no numeric code (nothing is invented), and for <see cref="Empty"/>.
    /// </summary>
    public string NumericCode => _row?.NumericCode ?? string.Empty;

    /// <summary>
    /// English short name as Unicode CLDR spells it (<c>"Poland"</c>, <c>"United States"</c>,
    /// <c>"South Korea"</c>, <c>"Bosnia &amp; Herzegovina"</c>) — the same string a browser's
    /// <c>Intl.DisplayNames(['en'], { type: 'region' })</c> shows, not the formal ISO name
    /// (<c>"Korea, Republic of"</c>). Empty string for <see cref="Empty"/>.
    /// </summary>
    public string Name => _row?.Name ?? string.Empty;

    /// <summary>
    /// The country's primary currency: its own ISO 4217 currency where one is in circulation
    /// (<c>PL</c> → <c>PLN</c>, <c>LS</c> → <c>LSL</c>, <c>PA</c> → <c>PAB</c>), otherwise the one it uses
    /// (<c>EC</c> → <c>USD</c>, <c>ME</c> → <c>EUR</c>). <see cref="Currency.Empty"/> for <c>AQ</c>
    /// (Antarctica has no currency) and for <see cref="Empty"/>.
    /// </summary>
    public Currency Currency => _row?.Currency ?? Currency.Empty;

    /// <summary>
    /// ITU-T E.164 country calling code with a leading plus (<c>"+48"</c>). Members of the North
    /// American Numbering Plan share <c>"+1"</c> (the area code is not part of it), Kazakhstan shares
    /// Russia's <c>"+7"</c>, and Vatican City is <c>"+39"</c> (its own +379 is unused). Empty string for
    /// the uninhabited <c>BV</c> and <c>HM</c>, and for <see cref="Empty"/>.
    /// </summary>
    public string CallingCode => _row?.CallingCode ?? string.Empty;

    /// <summary>
    /// True for the 27 member states of the European Union. Territories with their own ISO code that
    /// are legally part of the EU (Åland <c>AX</c>, the outermost regions <c>GF</c>, <c>GP</c>,
    /// <c>MQ</c>, <c>RE</c>, <c>YT</c>, <c>MF</c>) report false — check the parent state if you need
    /// the territorial scope.
    /// </summary>
    public bool IsEuMember => _row?.IsEuMember ?? false;

    /// <summary>
    /// The flag emoji (<c>"🇵🇱"</c> for <c>PL</c>), built from the two Unicode regional-indicator
    /// symbols of the code. A new string per call; empty for <see cref="Empty"/>. How it renders is up
    /// to the platform's fonts — Windows shows the two letters.
    /// </summary>
    public string Flag => _row is null
        ? string.Empty
        : string.Create(4, _row.Code, static (span, code) =>
        {
            // U+1F1E6 REGIONAL INDICATOR SYMBOL LETTER A is the surrogate pair D83C DDE6.
            span[0] = '\uD83C';
            span[1] = (char)('\uDDE6' + (code[0] - 'A'));
            span[2] = '\uD83C';
            span[3] = (char)('\uDDE6' + (code[1] - 'A'));
        });

    /// <summary>
    /// Every valid country (250: the ISO 3166-1 assigned codes plus <c>XK</c>), ordered by code.
    /// </summary>
    public static IReadOnlyList<Country> All => Table.All;

    // ===== Creation =====

    /// <summary>
    /// Creates a country from its code. Throws on invalid input — use <see cref="TryCreate"/> for
    /// untrusted text.
    /// </summary>
    public static Country Create(string code) => new(code);

    /// <summary>
    /// Reads a value a persistence layer stored — an EF Core value converter, a repository mapping a
    /// column. Never throws: text that no longer passes the current rules reads as <see cref="Empty"/>
    /// instead of failing the whole query.
    /// </summary>
    /// <remarks>Use it only for reading what was stored, never for user input.</remarks>
    public static Country FromStorage(string? value) => TryCreate(value, out var stored) ? stored : Empty;

    /// <summary>
    /// Tries to create a country without throwing.
    /// </summary>
    /// <param name="code">Two-letter code, case-insensitive; surrounding whitespace is ignored.</param>
    /// <param name="country">The country, or <see cref="Empty"/>.</param>
    /// <returns>True if <paramref name="code"/> is an assigned ISO 3166-1 alpha-2 code (or <c>XK</c>).</returns>
    public static bool TryCreate(string? code, out Country country)
    {
        if (code is not null && TryFind(code, out var row))
        {
            country = new Country(row);
            return true;
        }

        country = Empty;
        return false;
    }

    /// <summary>
    /// Validates that a string is a code <see cref="TryCreate"/> would accept.
    /// </summary>
    public static bool IsValid(string? code) => code is not null && TryFind(code, out _);

    /// <inheritdoc />
    public static Country Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);

        if (TryFind(s, out var row))
            return new Country(row);

        throw new FormatException($"Cannot parse '{s}' as Country.");
    }

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Country result)
        => TryCreate(s, out result);

    /// <inheritdoc />
    public static Country Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryFind(s, out var row))
            return new Country(row);

        throw new FormatException("Cannot parse as Country.");
    }

    /// <inheritdoc />
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Country result)
    {
        if (TryFind(s, out var row))
        {
            result = new Country(row);
            return true;
        }

        result = Empty;
        return false;
    }

    // ===== Equality and ordering =====

    /// <inheritdoc />
    public bool Equals(Country other) => ReferenceEquals(_row, other._row);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Country other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _row is null ? 0 : _row.Code.GetHashCode(StringComparison.Ordinal);

    /// <summary>
    /// Orders by code, ordinally; <see cref="Empty"/> first.
    /// </summary>
    public int CompareTo(Country other) => string.CompareOrdinal(Code, other.Code);

    /// <summary>Compares two countries for equality.</summary>
    public static bool operator ==(Country left, Country right) => left.Equals(right);

    /// <summary>Compares two countries for inequality.</summary>
    public static bool operator !=(Country left, Country right) => !left.Equals(right);

    /// <summary>Code order; see <see cref="CompareTo"/>.</summary>
    public static bool operator <(Country left, Country right) => left.CompareTo(right) < 0;

    /// <summary>Code order; see <see cref="CompareTo"/>.</summary>
    public static bool operator <=(Country left, Country right) => left.CompareTo(right) <= 0;

    /// <summary>Code order; see <see cref="CompareTo"/>.</summary>
    public static bool operator >(Country left, Country right) => left.CompareTo(right) > 0;

    /// <summary>Code order; see <see cref="CompareTo"/>.</summary>
    public static bool operator >=(Country left, Country right) => left.CompareTo(right) >= 0;

    // ===== Conversions =====

    /// <summary>
    /// Converts to the alpha-2 <see cref="Code"/>.
    /// </summary>
    public static implicit operator string(Country country) => country.Code;

    /// <summary>
    /// Converts a code to a country. Returns <see cref="Empty"/> for null, blank or invalid input — no
    /// exception, like <see cref="Currency"/> and <see cref="Culture"/>.
    /// </summary>
    public static implicit operator Country(string? code) => TryCreate(code, out var country) ? country : Empty;

    /// <inheritdoc />
    public override string ToString() => Code;

    // ===== Lookup =====

    private static bool TryFind(ReadOnlySpan<char> text, [NotNullWhen(true)] out Row? row)
    {
        row = null;

        text = text.Trim();
        if (text.Length != 2 || !char.IsAsciiLetter(text[0]) || !char.IsAsciiLetter(text[1]))
            return false;

        // ASCII letters only, so clearing bit 5 upper-cases them.
        Span<char> code = [(char)(text[0] & ~0x20), (char)(text[1] & ~0x20)];
        return Table.ByCode.TryGetValue(code, out row);
    }

    private sealed class Row(string code, string alpha3, string numericCode, string name, string currency, string callingCode, bool eu = false)
    {
        public readonly string Code = code;
        public readonly string Alpha3 = alpha3;
        public readonly string NumericCode = numericCode;
        public readonly string Name = name;
        public readonly Currency Currency = currency.Length == 0 ? Currency.Empty : new Currency(currency);
        public readonly string CallingCode = callingCode;
        public readonly bool IsEuMember = eu;
    }

    /// <summary>
    /// The reference table, built once on first use.
    /// </summary>
    /// <remarks>
    /// <para>Sources, cross-checked against each other: ISO 3166-1 (alpha-2, alpha-3, numeric),
    /// ISO 4217 (currency), ITU-T E.164 (calling code), Unicode CLDR 47 English region names, and the
    /// EU's list of member states. Where the operating system's copies are stale they were not followed:
    /// Sudan is 729 (736 before 2011), Bulgaria uses EUR (since 2026-01-01), Curaçao and Sint Maarten
    /// use XCG (the Caribbean guilder replaced ANG in 2025), Zimbabwe uses ZWG (since 2024), Kosovo's
    /// calling code is +383 (since 2016).</para>
    /// <para>Rows: code, alpha-3, numeric, English name, currency, calling code, EU member.</para>
    /// </remarks>
    private static class Table
    {
        public static readonly FrozenDictionary<string, Row> Rows = Build(
        [
            new("AD", "AND", "020", "Andorra",                                  "EUR", "+376"),
            new("AE", "ARE", "784", "United Arab Emirates",                     "AED", "+971"),
            new("AF", "AFG", "004", "Afghanistan",                              "AFN", "+93"),
            new("AG", "ATG", "028", "Antigua & Barbuda",                        "XCD", "+1"),
            new("AI", "AIA", "660", "Anguilla",                                 "XCD", "+1"),
            new("AL", "ALB", "008", "Albania",                                  "ALL", "+355"),
            new("AM", "ARM", "051", "Armenia",                                  "AMD", "+374"),
            new("AO", "AGO", "024", "Angola",                                   "AOA", "+244"),
            new("AQ", "ATA", "010", "Antarctica",                               "",    "+672"),
            new("AR", "ARG", "032", "Argentina",                                "ARS", "+54"),
            new("AS", "ASM", "016", "American Samoa",                           "USD", "+1"),
            new("AT", "AUT", "040", "Austria",                                  "EUR", "+43", eu: true),
            new("AU", "AUS", "036", "Australia",                                "AUD", "+61"),
            new("AW", "ABW", "533", "Aruba",                                    "AWG", "+297"),
            new("AX", "ALA", "248", "Åland Islands",                            "EUR", "+358"),
            new("AZ", "AZE", "031", "Azerbaijan",                               "AZN", "+994"),
            new("BA", "BIH", "070", "Bosnia & Herzegovina",                     "BAM", "+387"),
            new("BB", "BRB", "052", "Barbados",                                 "BBD", "+1"),
            new("BD", "BGD", "050", "Bangladesh",                               "BDT", "+880"),
            new("BE", "BEL", "056", "Belgium",                                  "EUR", "+32", eu: true),
            new("BF", "BFA", "854", "Burkina Faso",                             "XOF", "+226"),
            new("BG", "BGR", "100", "Bulgaria",                                 "EUR", "+359", eu: true),
            new("BH", "BHR", "048", "Bahrain",                                  "BHD", "+973"),
            new("BI", "BDI", "108", "Burundi",                                  "BIF", "+257"),
            new("BJ", "BEN", "204", "Benin",                                    "XOF", "+229"),
            new("BL", "BLM", "652", "St. Barthélemy",                           "EUR", "+590"),
            new("BM", "BMU", "060", "Bermuda",                                  "BMD", "+1"),
            new("BN", "BRN", "096", "Brunei",                                   "BND", "+673"),
            new("BO", "BOL", "068", "Bolivia",                                  "BOB", "+591"),
            new("BQ", "BES", "535", "Caribbean Netherlands",                    "USD", "+599"),
            new("BR", "BRA", "076", "Brazil",                                   "BRL", "+55"),
            new("BS", "BHS", "044", "Bahamas",                                  "BSD", "+1"),
            new("BT", "BTN", "064", "Bhutan",                                   "BTN", "+975"),
            new("BV", "BVT", "074", "Bouvet Island",                            "NOK", ""),
            new("BW", "BWA", "072", "Botswana",                                 "BWP", "+267"),
            new("BY", "BLR", "112", "Belarus",                                  "BYN", "+375"),
            new("BZ", "BLZ", "084", "Belize",                                   "BZD", "+501"),
            new("CA", "CAN", "124", "Canada",                                   "CAD", "+1"),
            new("CC", "CCK", "166", "Cocos (Keeling) Islands",                  "AUD", "+61"),
            new("CD", "COD", "180", "Congo - Kinshasa",                         "CDF", "+243"),
            new("CF", "CAF", "140", "Central African Republic",                 "XAF", "+236"),
            new("CG", "COG", "178", "Congo - Brazzaville",                      "XAF", "+242"),
            new("CH", "CHE", "756", "Switzerland",                              "CHF", "+41"),
            new("CI", "CIV", "384", "Côte d’Ivoire",                            "XOF", "+225"),
            new("CK", "COK", "184", "Cook Islands",                             "NZD", "+682"),
            new("CL", "CHL", "152", "Chile",                                    "CLP", "+56"),
            new("CM", "CMR", "120", "Cameroon",                                 "XAF", "+237"),
            new("CN", "CHN", "156", "China",                                    "CNY", "+86"),
            new("CO", "COL", "170", "Colombia",                                 "COP", "+57"),
            new("CR", "CRI", "188", "Costa Rica",                               "CRC", "+506"),
            new("CU", "CUB", "192", "Cuba",                                     "CUP", "+53"),
            new("CV", "CPV", "132", "Cape Verde",                               "CVE", "+238"),
            new("CW", "CUW", "531", "Curaçao",                                  "XCG", "+599"),
            new("CX", "CXR", "162", "Christmas Island",                         "AUD", "+61"),
            new("CY", "CYP", "196", "Cyprus",                                   "EUR", "+357", eu: true),
            new("CZ", "CZE", "203", "Czechia",                                  "CZK", "+420", eu: true),
            new("DE", "DEU", "276", "Germany",                                  "EUR", "+49", eu: true),
            new("DJ", "DJI", "262", "Djibouti",                                 "DJF", "+253"),
            new("DK", "DNK", "208", "Denmark",                                  "DKK", "+45", eu: true),
            new("DM", "DMA", "212", "Dominica",                                 "XCD", "+1"),
            new("DO", "DOM", "214", "Dominican Republic",                       "DOP", "+1"),
            new("DZ", "DZA", "012", "Algeria",                                  "DZD", "+213"),
            new("EC", "ECU", "218", "Ecuador",                                  "USD", "+593"),
            new("EE", "EST", "233", "Estonia",                                  "EUR", "+372", eu: true),
            new("EG", "EGY", "818", "Egypt",                                    "EGP", "+20"),
            new("EH", "ESH", "732", "Western Sahara",                           "MAD", "+212"),
            new("ER", "ERI", "232", "Eritrea",                                  "ERN", "+291"),
            new("ES", "ESP", "724", "Spain",                                    "EUR", "+34", eu: true),
            new("ET", "ETH", "231", "Ethiopia",                                 "ETB", "+251"),
            new("FI", "FIN", "246", "Finland",                                  "EUR", "+358", eu: true),
            new("FJ", "FJI", "242", "Fiji",                                     "FJD", "+679"),
            new("FK", "FLK", "238", "Falkland Islands",                         "FKP", "+500"),
            new("FM", "FSM", "583", "Micronesia",                               "USD", "+691"),
            new("FO", "FRO", "234", "Faroe Islands",                            "DKK", "+298"),
            new("FR", "FRA", "250", "France",                                   "EUR", "+33", eu: true),
            new("GA", "GAB", "266", "Gabon",                                    "XAF", "+241"),
            new("GB", "GBR", "826", "United Kingdom",                           "GBP", "+44"),
            new("GD", "GRD", "308", "Grenada",                                  "XCD", "+1"),
            new("GE", "GEO", "268", "Georgia",                                  "GEL", "+995"),
            new("GF", "GUF", "254", "French Guiana",                            "EUR", "+594"),
            new("GG", "GGY", "831", "Guernsey",                                 "GBP", "+44"),
            new("GH", "GHA", "288", "Ghana",                                    "GHS", "+233"),
            new("GI", "GIB", "292", "Gibraltar",                                "GIP", "+350"),
            new("GL", "GRL", "304", "Greenland",                                "DKK", "+299"),
            new("GM", "GMB", "270", "Gambia",                                   "GMD", "+220"),
            new("GN", "GIN", "324", "Guinea",                                   "GNF", "+224"),
            new("GP", "GLP", "312", "Guadeloupe",                               "EUR", "+590"),
            new("GQ", "GNQ", "226", "Equatorial Guinea",                        "XAF", "+240"),
            new("GR", "GRC", "300", "Greece",                                   "EUR", "+30", eu: true),
            new("GS", "SGS", "239", "South Georgia & South Sandwich Islands",   "GBP", "+500"),
            new("GT", "GTM", "320", "Guatemala",                                "GTQ", "+502"),
            new("GU", "GUM", "316", "Guam",                                     "USD", "+1"),
            new("GW", "GNB", "624", "Guinea-Bissau",                            "XOF", "+245"),
            new("GY", "GUY", "328", "Guyana",                                   "GYD", "+592"),
            new("HK", "HKG", "344", "Hong Kong SAR China",                      "HKD", "+852"),
            new("HM", "HMD", "334", "Heard & McDonald Islands",                 "AUD", ""),
            new("HN", "HND", "340", "Honduras",                                 "HNL", "+504"),
            new("HR", "HRV", "191", "Croatia",                                  "EUR", "+385", eu: true),
            new("HT", "HTI", "332", "Haiti",                                    "HTG", "+509"),
            new("HU", "HUN", "348", "Hungary",                                  "HUF", "+36", eu: true),
            new("ID", "IDN", "360", "Indonesia",                                "IDR", "+62"),
            new("IE", "IRL", "372", "Ireland",                                  "EUR", "+353", eu: true),
            new("IL", "ISR", "376", "Israel",                                   "ILS", "+972"),
            new("IM", "IMN", "833", "Isle of Man",                              "GBP", "+44"),
            new("IN", "IND", "356", "India",                                    "INR", "+91"),
            new("IO", "IOT", "086", "British Indian Ocean Territory",           "USD", "+246"),
            new("IQ", "IRQ", "368", "Iraq",                                     "IQD", "+964"),
            new("IR", "IRN", "364", "Iran",                                     "IRR", "+98"),
            new("IS", "ISL", "352", "Iceland",                                  "ISK", "+354"),
            new("IT", "ITA", "380", "Italy",                                    "EUR", "+39", eu: true),
            new("JE", "JEY", "832", "Jersey",                                   "GBP", "+44"),
            new("JM", "JAM", "388", "Jamaica",                                  "JMD", "+1"),
            new("JO", "JOR", "400", "Jordan",                                   "JOD", "+962"),
            new("JP", "JPN", "392", "Japan",                                    "JPY", "+81"),
            new("KE", "KEN", "404", "Kenya",                                    "KES", "+254"),
            new("KG", "KGZ", "417", "Kyrgyzstan",                               "KGS", "+996"),
            new("KH", "KHM", "116", "Cambodia",                                 "KHR", "+855"),
            new("KI", "KIR", "296", "Kiribati",                                 "AUD", "+686"),
            new("KM", "COM", "174", "Comoros",                                  "KMF", "+269"),
            new("KN", "KNA", "659", "St. Kitts & Nevis",                        "XCD", "+1"),
            new("KP", "PRK", "408", "North Korea",                              "KPW", "+850"),
            new("KR", "KOR", "410", "South Korea",                              "KRW", "+82"),
            new("KW", "KWT", "414", "Kuwait",                                   "KWD", "+965"),
            new("KY", "CYM", "136", "Cayman Islands",                           "KYD", "+1"),
            new("KZ", "KAZ", "398", "Kazakhstan",                               "KZT", "+7"),
            new("LA", "LAO", "418", "Laos",                                     "LAK", "+856"),
            new("LB", "LBN", "422", "Lebanon",                                  "LBP", "+961"),
            new("LC", "LCA", "662", "St. Lucia",                                "XCD", "+1"),
            new("LI", "LIE", "438", "Liechtenstein",                            "CHF", "+423"),
            new("LK", "LKA", "144", "Sri Lanka",                                "LKR", "+94"),
            new("LR", "LBR", "430", "Liberia",                                  "LRD", "+231"),
            new("LS", "LSO", "426", "Lesotho",                                  "LSL", "+266"),
            new("LT", "LTU", "440", "Lithuania",                                "EUR", "+370", eu: true),
            new("LU", "LUX", "442", "Luxembourg",                               "EUR", "+352", eu: true),
            new("LV", "LVA", "428", "Latvia",                                   "EUR", "+371", eu: true),
            new("LY", "LBY", "434", "Libya",                                    "LYD", "+218"),
            new("MA", "MAR", "504", "Morocco",                                  "MAD", "+212"),
            new("MC", "MCO", "492", "Monaco",                                   "EUR", "+377"),
            new("MD", "MDA", "498", "Moldova",                                  "MDL", "+373"),
            new("ME", "MNE", "499", "Montenegro",                               "EUR", "+382"),
            new("MF", "MAF", "663", "St. Martin",                               "EUR", "+590"),
            new("MG", "MDG", "450", "Madagascar",                               "MGA", "+261"),
            new("MH", "MHL", "584", "Marshall Islands",                         "USD", "+692"),
            new("MK", "MKD", "807", "North Macedonia",                          "MKD", "+389"),
            new("ML", "MLI", "466", "Mali",                                     "XOF", "+223"),
            new("MM", "MMR", "104", "Myanmar (Burma)",                          "MMK", "+95"),
            new("MN", "MNG", "496", "Mongolia",                                 "MNT", "+976"),
            new("MO", "MAC", "446", "Macao SAR China",                          "MOP", "+853"),
            new("MP", "MNP", "580", "Northern Mariana Islands",                 "USD", "+1"),
            new("MQ", "MTQ", "474", "Martinique",                               "EUR", "+596"),
            new("MR", "MRT", "478", "Mauritania",                               "MRU", "+222"),
            new("MS", "MSR", "500", "Montserrat",                               "XCD", "+1"),
            new("MT", "MLT", "470", "Malta",                                    "EUR", "+356", eu: true),
            new("MU", "MUS", "480", "Mauritius",                                "MUR", "+230"),
            new("MV", "MDV", "462", "Maldives",                                 "MVR", "+960"),
            new("MW", "MWI", "454", "Malawi",                                   "MWK", "+265"),
            new("MX", "MEX", "484", "Mexico",                                   "MXN", "+52"),
            new("MY", "MYS", "458", "Malaysia",                                 "MYR", "+60"),
            new("MZ", "MOZ", "508", "Mozambique",                               "MZN", "+258"),
            new("NA", "NAM", "516", "Namibia",                                  "NAD", "+264"),
            new("NC", "NCL", "540", "New Caledonia",                            "XPF", "+687"),
            new("NE", "NER", "562", "Niger",                                    "XOF", "+227"),
            new("NF", "NFK", "574", "Norfolk Island",                           "AUD", "+672"),
            new("NG", "NGA", "566", "Nigeria",                                  "NGN", "+234"),
            new("NI", "NIC", "558", "Nicaragua",                                "NIO", "+505"),
            new("NL", "NLD", "528", "Netherlands",                              "EUR", "+31", eu: true),
            new("NO", "NOR", "578", "Norway",                                   "NOK", "+47"),
            new("NP", "NPL", "524", "Nepal",                                    "NPR", "+977"),
            new("NR", "NRU", "520", "Nauru",                                    "AUD", "+674"),
            new("NU", "NIU", "570", "Niue",                                     "NZD", "+683"),
            new("NZ", "NZL", "554", "New Zealand",                              "NZD", "+64"),
            new("OM", "OMN", "512", "Oman",                                     "OMR", "+968"),
            new("PA", "PAN", "591", "Panama",                                   "PAB", "+507"),
            new("PE", "PER", "604", "Peru",                                     "PEN", "+51"),
            new("PF", "PYF", "258", "French Polynesia",                         "XPF", "+689"),
            new("PG", "PNG", "598", "Papua New Guinea",                         "PGK", "+675"),
            new("PH", "PHL", "608", "Philippines",                              "PHP", "+63"),
            new("PK", "PAK", "586", "Pakistan",                                 "PKR", "+92"),
            new("PL", "POL", "616", "Poland",                                   "PLN", "+48", eu: true),
            new("PM", "SPM", "666", "St. Pierre & Miquelon",                    "EUR", "+508"),
            new("PN", "PCN", "612", "Pitcairn Islands",                         "NZD", "+64"),
            new("PR", "PRI", "630", "Puerto Rico",                              "USD", "+1"),
            new("PS", "PSE", "275", "Palestinian Territories",                  "ILS", "+970"),
            new("PT", "PRT", "620", "Portugal",                                 "EUR", "+351", eu: true),
            new("PW", "PLW", "585", "Palau",                                    "USD", "+680"),
            new("PY", "PRY", "600", "Paraguay",                                 "PYG", "+595"),
            new("QA", "QAT", "634", "Qatar",                                    "QAR", "+974"),
            new("RE", "REU", "638", "Réunion",                                  "EUR", "+262"),
            new("RO", "ROU", "642", "Romania",                                  "RON", "+40", eu: true),
            new("RS", "SRB", "688", "Serbia",                                   "RSD", "+381"),
            new("RU", "RUS", "643", "Russia",                                   "RUB", "+7"),
            new("RW", "RWA", "646", "Rwanda",                                   "RWF", "+250"),
            new("SA", "SAU", "682", "Saudi Arabia",                             "SAR", "+966"),
            new("SB", "SLB", "090", "Solomon Islands",                          "SBD", "+677"),
            new("SC", "SYC", "690", "Seychelles",                               "SCR", "+248"),
            new("SD", "SDN", "729", "Sudan",                                    "SDG", "+249"),
            new("SE", "SWE", "752", "Sweden",                                   "SEK", "+46", eu: true),
            new("SG", "SGP", "702", "Singapore",                                "SGD", "+65"),
            new("SH", "SHN", "654", "St. Helena",                               "SHP", "+290"),
            new("SI", "SVN", "705", "Slovenia",                                 "EUR", "+386", eu: true),
            new("SJ", "SJM", "744", "Svalbard & Jan Mayen",                     "NOK", "+47"),
            new("SK", "SVK", "703", "Slovakia",                                 "EUR", "+421", eu: true),
            new("SL", "SLE", "694", "Sierra Leone",                             "SLE", "+232"),
            new("SM", "SMR", "674", "San Marino",                               "EUR", "+378"),
            new("SN", "SEN", "686", "Senegal",                                  "XOF", "+221"),
            new("SO", "SOM", "706", "Somalia",                                  "SOS", "+252"),
            new("SR", "SUR", "740", "Suriname",                                 "SRD", "+597"),
            new("SS", "SSD", "728", "South Sudan",                              "SSP", "+211"),
            new("ST", "STP", "678", "São Tomé & Príncipe",                      "STN", "+239"),
            new("SV", "SLV", "222", "El Salvador",                              "USD", "+503"),
            new("SX", "SXM", "534", "Sint Maarten",                             "XCG", "+1"),
            new("SY", "SYR", "760", "Syria",                                    "SYP", "+963"),
            new("SZ", "SWZ", "748", "Eswatini",                                 "SZL", "+268"),
            new("TC", "TCA", "796", "Turks & Caicos Islands",                   "USD", "+1"),
            new("TD", "TCD", "148", "Chad",                                     "XAF", "+235"),
            new("TF", "ATF", "260", "French Southern Territories",              "EUR", "+262"),
            new("TG", "TGO", "768", "Togo",                                     "XOF", "+228"),
            new("TH", "THA", "764", "Thailand",                                 "THB", "+66"),
            new("TJ", "TJK", "762", "Tajikistan",                               "TJS", "+992"),
            new("TK", "TKL", "772", "Tokelau",                                  "NZD", "+690"),
            new("TL", "TLS", "626", "Timor-Leste",                              "USD", "+670"),
            new("TM", "TKM", "795", "Turkmenistan",                             "TMT", "+993"),
            new("TN", "TUN", "788", "Tunisia",                                  "TND", "+216"),
            new("TO", "TON", "776", "Tonga",                                    "TOP", "+676"),
            new("TR", "TUR", "792", "Türkiye",                                  "TRY", "+90"),
            new("TT", "TTO", "780", "Trinidad & Tobago",                        "TTD", "+1"),
            new("TV", "TUV", "798", "Tuvalu",                                   "AUD", "+688"),
            new("TW", "TWN", "158", "Taiwan",                                   "TWD", "+886"),
            new("TZ", "TZA", "834", "Tanzania",                                 "TZS", "+255"),
            new("UA", "UKR", "804", "Ukraine",                                  "UAH", "+380"),
            new("UG", "UGA", "800", "Uganda",                                   "UGX", "+256"),
            new("UM", "UMI", "581", "U.S. Outlying Islands",                    "USD", "+1"),
            new("US", "USA", "840", "United States",                            "USD", "+1"),
            new("UY", "URY", "858", "Uruguay",                                  "UYU", "+598"),
            new("UZ", "UZB", "860", "Uzbekistan",                               "UZS", "+998"),
            new("VA", "VAT", "336", "Vatican City",                             "EUR", "+39"),
            new("VC", "VCT", "670", "St. Vincent & Grenadines",                 "XCD", "+1"),
            new("VE", "VEN", "862", "Venezuela",                                "VES", "+58"),
            new("VG", "VGB", "092", "British Virgin Islands",                   "USD", "+1"),
            new("VI", "VIR", "850", "U.S. Virgin Islands",                      "USD", "+1"),
            new("VN", "VNM", "704", "Vietnam",                                  "VND", "+84"),
            new("VU", "VUT", "548", "Vanuatu",                                  "VUV", "+678"),
            new("WF", "WLF", "876", "Wallis & Futuna",                          "XPF", "+681"),
            new("WS", "WSM", "882", "Samoa",                                    "WST", "+685"),
            new("XK", "XKX", "",    "Kosovo",                                   "EUR", "+383"),
            new("YE", "YEM", "887", "Yemen",                                    "YER", "+967"),
            new("YT", "MYT", "175", "Mayotte",                                  "EUR", "+262"),
            new("ZA", "ZAF", "710", "South Africa",                             "ZAR", "+27"),
            new("ZM", "ZMB", "894", "Zambia",                                   "ZMW", "+260"),
            new("ZW", "ZWE", "716", "Zimbabwe",                                 "ZWG", "+263"),
        ]);

        public static readonly FrozenDictionary<string, Row>.AlternateLookup<ReadOnlySpan<char>> ByCode =
            Rows.GetAlternateLookup<ReadOnlySpan<char>>();

        public static readonly IReadOnlyList<Country> All = Array.AsReadOnly(
            Rows.Values.OrderBy(static row => row.Code, StringComparer.Ordinal).Select(static row => new Country(row)).ToArray());

        private static FrozenDictionary<string, Row> Build(ReadOnlySpan<Row> rows)
        {
            var map = new Dictionary<string, Row>(rows.Length, StringComparer.Ordinal);
            foreach (var row in rows)
                map.Add(row.Code, row);   // throws on a duplicate code

            return map.ToFrozenDictionary(StringComparer.Ordinal);
        }
    }
}

/// <summary>
/// JSON converter for <see cref="Country"/>. Writes the alpha-2 code (<c>"PL"</c>); reads leniently —
/// null, non-string tokens and unknown codes become <see cref="Country.Empty"/> instead of throwing.
/// </summary>
public sealed class CountryJsonConverter : JsonConverter<Country>
{
    // Two letters plus surrounding whitespace, generously; even fully \u-escaped.
    private const int MaxEncodedLength = 16 * 6;

    /// <inheritdoc />
    public override Country Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // One policy for every value object: null and blank text are Empty, anything else that is
        // not a valid value is a JsonException (a 400), never a silent Empty.
        if (reader.TokenType == JsonTokenType.Null)
            return Country.Empty;
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Cannot read Country from a JSON {reader.TokenType}; expected a string.");

        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (length > MaxEncodedLength)
            throw new JsonException("Invalid Country: the text is too long.");

        // Unescaped text is never longer (in chars) than its encoded form (in bytes).
        Span<char> buffer = stackalloc char[(int)length];
        var written = reader.CopyString(buffer);
        var text = buffer[..written];
        if (text.IsWhiteSpace())
            return Country.Empty;

        return Country.TryParse(text, null, out var country) ? country : throw new JsonException("Invalid Country.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Country value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.Code);
}
