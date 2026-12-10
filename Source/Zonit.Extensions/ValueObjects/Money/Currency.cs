using System.Collections.Frozen;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// Represents a currency identified by its ISO 4217 alphabetic code (for fiat) or
/// a commonly accepted ticker (for cryptocurrencies). Examples: <c>USD</c>, <c>EUR</c>,
/// <c>PLN</c>, <c>GBP</c>, <c>JPY</c>, <c>BTC</c>, <c>ETH</c>. Only listed codes are accepted.
/// </summary>
/// <remarks>
/// This is a DDD value object designed for:
/// <list type="bullet">
///   <item>Entity Framework Core (stored as the alphabetic code, e.g. "USD")</item>
///   <item>Blazor form validation (via <see cref="TypeConverter"/>)</item>
///   <item>JSON serialization (via <see cref="JsonConverter"/>)</item>
///   <item>Model binding in ASP.NET Core</item>
/// </list>
/// <para>
/// The list (<see cref="GetKnownCurrencies"/>) is every current ISO 4217 code — including funds,
/// precious metals and <c>XDR</c>, but not <c>XTS</c> (testing) or <c>XXX</c> (no currency, which is
/// <see cref="Empty"/>) — plus ISO codes withdrawn since 2010 (<c>HRK</c>, <c>ANG</c>, <c>VEF</c> …),
/// the offshore yuan <c>CNH</c> and the major cryptocurrency tickers. Any other code is rejected:
/// the constructor throws <see cref="ArgumentException"/>, <see cref="TryCreate"/> returns
/// <see langword="false"/>, and the implicit conversion and JSON give <see cref="Empty"/>.
/// The one exception is <see cref="FromStorage"/>, which reads back a code an earlier version stored
/// even when it is not listed.
/// Every currency exposes <see cref="Name"/>, <see cref="DecimalDigits"/> (the ISO minor unit) and
/// <see cref="IsCrypto"/>; <see cref="Symbol"/> is empty where there is no unambiguous sign.
/// </para>
/// <para>
/// <c>default(Currency).Code</c> returns an empty string. Use <see cref="Empty"/> explicitly,
/// or one of the predefined constants (<see cref="USD"/>, <see cref="EUR"/>, <see cref="PLN"/>, ...).
/// </para>
/// </remarks>
[TypeConverter(typeof(ValueObjectTypeConverter<Currency>))]
[JsonConverter(typeof(CurrencyJsonConverter))]
public readonly struct Currency : IEquatable<Currency>, IComparable<Currency>, IParsable<Currency>, ISpanParsable<Currency>
{
    /// <summary>
    /// Maximum length of a currency code (e.g., crypto tickers like "USDT", "USDC", "DOGE").
    /// </summary>
    public const int MaxLength = 10;

    /// <summary>
    /// Minimum length the syntax check accepts. Every listed code (see <see cref="GetKnownCurrencies"/>)
    /// has at least 3 characters.
    /// </summary>
    public const int MinLength = 2;

    /// <summary>
    /// Empty currency instance. Equivalent to <c>default(Currency)</c>.
    /// </summary>
    public static readonly Currency Empty = default;

    private readonly string? _code;

    /// <summary>
    /// The currency code, always uppercase (e.g., "USD", "PLN", "BTC").
    /// Returns empty string for <see cref="Empty"/>.
    /// </summary>
    public string Code => _code ?? string.Empty;

    /// <summary>
    /// Alias for <see cref="Code"/>. Provided for consistency with other Zonit value objects
    /// (Title.Value, Description.Value, ...).
    /// </summary>
    public string Value => Code;

    /// <summary>
    /// Indicates whether the currency has a meaningful value.
    /// </summary>
    public bool HasValue => !string.IsNullOrEmpty(_code);

    /// <summary>
    /// Currency symbol (e.g., "$", "€", "zł"). Returns empty string when no symbol is defined
    /// for this currency; consumers should fall back to <see cref="Code"/>.
    /// </summary>
    public string Symbol => GetMetadata().Symbol;

    /// <summary>
    /// Human-readable English name (e.g., "United States Dollar"). Empty for <see cref="Empty"/>.
    /// </summary>
    public string Name => GetMetadata().Name;

    /// <summary>
    /// Number of fractional digits used when displaying amounts in this currency: the ISO 4217 minor
    /// unit for fiat (USD = 2, JPY = 0, KWD = 3, CLF = 4; 2 where ISO gives none, as for XAU), the chain's
    /// base unit for crypto (BTC = 8, ETH = 18). 2 for <see cref="Empty"/>.
    /// </summary>
    public int DecimalDigits => GetMetadata().DecimalDigits;

    /// <summary>
    /// True if this is a known cryptocurrency (BTC, ETH, ...). False for fiat or unknown codes.
    /// </summary>
    public bool IsCrypto => GetMetadata().IsCrypto;

    /// <summary>
    /// True if the code matches a predefined fiat or crypto currency (see <see cref="GetKnownCurrencies"/>).
    /// Every <see cref="Currency"/> created from input is listed; only one read back by
    /// <see cref="FromStorage"/> can have a value and still be unknown (no name, no symbol, 2 digits).
    /// </summary>
    public bool IsKnown => HasValue && KnownCurrencies.ContainsKey(_code!);

    /// <summary>
    /// Creates a new currency from the specified code.
    /// </summary>
    /// <param name="code">Currency code (case-insensitive). Will be normalized to upper-case.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is empty, too short, too long,
    /// contains invalid characters, or is not a listed currency (see <see cref="GetKnownCurrencies"/>).</exception>
    public Currency(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        var normalized = Normalize(code);
        if (!IsValidCode(normalized, out var error))
            throw new ArgumentException(error, nameof(code));

        _code = normalized;
    }

    /// <summary>
    /// Formats <paramref name="amount"/> as money in this currency the way <paramref name="formatProvider"/>
    /// formats money: with its currency pattern (which side the symbol goes on, the space, how a negative
    /// amount looks) and its separators, but with this currency's <see cref="Symbol"/> (or <see cref="Code"/>
    /// when it has none) and <see cref="DecimalDigits"/>.
    /// </summary>
    /// <param name="amount">The amount, rounded half away from zero to <see cref="DecimalDigits"/>.</param>
    /// <param name="formatProvider">A culture or a <see cref="NumberFormatInfo"/>; <see langword="null"/> means
    /// <see cref="CultureInfo.CurrentCulture"/>. Its own currency symbol and digit count are not used.</param>
    /// <returns>
    /// <c>"$19.99"</c> (USD in en-US), <c>"19,99 zł"</c> (PLN in pl-PL), <c>"19,99 $"</c> (USD in pl-PL),
    /// <c>"-$5.00"</c> (en-US). A symbol that is a word or a code (<c>"CHF"</c>, <c>"kr"</c>, <c>"USDT"</c>)
    /// is kept apart from the number by a space even where the culture's pattern has none:
    /// <c>"CHF 19.99"</c> in en-US. <see cref="Empty"/> formats a plain number with 2 decimals.
    /// </returns>
    public string Format(decimal amount, IFormatProvider? formatProvider = null)
    {
        var culture = NumberFormatInfo.GetInstance(formatProvider);
        if (!HasValue)
            return amount.ToString("N2", culture);

        var meta = GetMetadata();
        var symbol = string.IsNullOrEmpty(meta.Symbol) ? Code : meta.Symbol;

        var info = (NumberFormatInfo)culture.Clone();
        info.CurrencySymbol = symbol;
        info.CurrencyDecimalDigits = meta.DecimalDigits;
        SeparateWordSymbol(info, symbol);

        return amount.ToString("C", info);
    }

    /// <summary>
    /// CLDR's currency spacing: where the pattern puts the symbol right against the number and the symbol's
    /// character on that side is not a symbol character (<c>"CHF"</c>, <c>"kr"</c>, <c>"Ξ"</c> — unlike
    /// <c>"$"</c> or <c>"R$"</c>), switch to the same pattern with a space.
    /// </summary>
    private static void SeparateWordSymbol(NumberFormatInfo info, string symbol)
    {
        var before = !char.IsSymbol(symbol[^1]); // the symbol precedes the number
        var after = !char.IsSymbol(symbol[0]);   // the symbol follows the number

        info.CurrencyPositivePattern = info.CurrencyPositivePattern switch
        {
            0 when before => 2,  // $n  -> $ n
            1 when after => 3,   // n$  -> n $
            var pattern => pattern,
        };

        info.CurrencyNegativePattern = info.CurrencyNegativePattern switch
        {
            0 when before => 14, // ($n) -> ($ n)
            1 when before => 9,  // -$n  -> -$ n
            2 when before => 12, // $-n  -> $ -n
            3 when before => 11, // $n-  -> $ n-
            4 when after => 15,  // (n$) -> (n $)
            5 when after => 8,   // -n$  -> -n $
            6 when after => 13,  // n-$  -> n- $
            7 when after => 10,  // n$-  -> n $-
            var pattern => pattern,
        };
    }

    /// <inheritdoc />
    public bool Equals(Currency other) => string.Equals(Code, other.Code, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Currency other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Code.GetHashCode(StringComparison.Ordinal);

    /// <summary>Compares two currencies for equality.</summary>
    public static bool operator ==(Currency left, Currency right) => left.Equals(right);

    /// <summary>Compares two currencies for inequality.</summary>
    public static bool operator !=(Currency left, Currency right) => !left.Equals(right);

    /// <inheritdoc />
    public int CompareTo(Currency other) => string.Compare(Code, other.Code, StringComparison.Ordinal);

    /// <summary>Compares two currencies for less than.</summary>
    public static bool operator <(Currency left, Currency right) => left.CompareTo(right) < 0;

    /// <summary>Compares two currencies for less than or equal.</summary>
    public static bool operator <=(Currency left, Currency right) => left.CompareTo(right) <= 0;

    /// <summary>Compares two currencies for greater than.</summary>
    public static bool operator >(Currency left, Currency right) => left.CompareTo(right) > 0;

    /// <summary>Compares two currencies for greater than or equal.</summary>
    public static bool operator >=(Currency left, Currency right) => left.CompareTo(right) >= 0;

    /// <summary>
    /// Converts <see cref="Currency"/> to its <see cref="Code"/> string.
    /// </summary>
    public static implicit operator string(Currency currency) => currency.Code;

    /// <summary>
    /// Converts a string to a <see cref="Currency"/>.
    /// Returns <see cref="Empty"/> for null/whitespace or invalid codes (no exception).
    /// </summary>
    public static implicit operator Currency(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return Empty;

        return TryCreate(code, out var currency) ? currency : Empty;
    }

    /// <inheritdoc />
    public override string ToString() => Code;

    /// <summary>
    /// Returns "USD ($)" or "BTC" when no symbol is defined.
    /// </summary>
    public string ToDisplayString()
    {
        if (!HasValue) return string.Empty;
        var sym = Symbol;
        return string.IsNullOrEmpty(sym) ? Code : $"{Code} ({sym})";
    }

    /// <summary>
    /// Creates a currency from the specified code. Throws on invalid input.
    /// </summary>
    public static Currency Create(string code) => new(code);

    /// <summary>
    /// Tries to create a currency from the specified code without throwing.
    /// </summary>
    /// <param name="code">Currency code (case-insensitive).</param>
    /// <param name="currency">Created currency or <see cref="Empty"/> if invalid.</param>
    /// <returns>True if a valid currency was created.</returns>
    public static bool TryCreate(string? code, out Currency currency)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            currency = Empty;
            return false;
        }

        var normalized = Normalize(code);
        if (!IsValidCode(normalized, out _))
        {
            currency = Empty;
            return false;
        }

        currency = new Currency(skipValidation: true, normalized);
        return true;
    }

    /// <summary>
    /// Validates that a string can be used as a currency code.
    /// </summary>
    public static bool IsValid(string? code) => !string.IsNullOrWhiteSpace(code) && IsValidCode(Normalize(code), out _);

    /// <inheritdoc />
    public static Currency Parse(string s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException($"Cannot parse '{s}' as Currency.");
    }

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Currency result)
        => TryCreate(s, out result);

    /// <inheritdoc />
    public static Currency Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException("Cannot parse as Currency.");
    }

    /// <inheritdoc />
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Currency result)
        => TryCreate(s.ToString(), out result);

    /// <summary>
    /// Reads a currency code that a persistence layer stored — an EF Core value converter, a
    /// repository mapping a column. Never throws, and never rejects what an earlier version wrote.
    /// </summary>
    /// <param name="code">The stored code.</param>
    /// <returns>
    /// <see cref="Empty"/> for <see langword="null"/> or blank; the listed currency for a listed code;
    /// for any other code, a <see cref="Currency"/> that keeps it as stored, with an empty
    /// <see cref="Name"/> and <see cref="Symbol"/>, 2 <see cref="DecimalDigits"/> and
    /// <see cref="IsKnown"/> <see langword="false"/> — what 10.x, which accepted any code, read.
    /// </returns>
    /// <remarks>
    /// <para>Stored records are an archive: a code that was valid when it was written (10.x took any
    /// 2–10 letters and digits) must read back even after it left the list. The code is trimmed and
    /// upper-cased, as 10.x did before writing it, so anything 10.x wrote reads back unchanged, and
    /// <see cref="Code"/> writes it back the same way, so loading and saving a row does not change it.</para>
    /// <para>Use it only for reading what was stored, <b>never for user input</b>: forms, APIs, JSON and
    /// configuration go through the constructor, <see cref="TryCreate"/> or the implicit conversion,
    /// which accept only listed codes.</para>
    /// </remarks>
    public static Currency FromStorage(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return Empty;

        return new Currency(skipValidation: true, Normalize(code));
    }

    /// <summary>
    /// Returns the list of all predefined (known) currencies.
    /// </summary>
    public static IReadOnlyCollection<Currency> GetKnownCurrencies()
        => KnownInOrder.Select(entry => new Currency(skipValidation: true, entry.Key)).ToArray();

    // ===== Private helpers =====

    /// <summary>Internal constructor that bypasses validation (for trusted callers).</summary>
    private Currency(bool skipValidation, string normalizedCode)
    {
        _ = skipValidation;
        _code = normalizedCode;
    }

    private static string Normalize(string code) => code.Trim().ToUpperInvariant();

    private static bool IsValidCode(string normalized, out string error)
    {
        if (string.IsNullOrEmpty(normalized))
        {
            error = "Currency code is required.";
            return false;
        }

        if (normalized.Length < MinLength)
        {
            error = $"Currency code must be at least {MinLength} characters long.";
            return false;
        }

        if (normalized.Length > MaxLength)
        {
            error = $"Currency code cannot exceed {MaxLength} characters.";
            return false;
        }

        for (var i = 0; i < normalized.Length; i++)
        {
            var c = normalized[i];
            if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')))
            {
                error = "Currency code can only contain letters and digits.";
                return false;
            }
        }

        if (!KnownCurrencies.ContainsKey(normalized))
        {
            error = $"'{normalized}' is not an ISO 4217 currency code or a supported cryptocurrency ticker.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private CurrencyMetadata GetMetadata()
    {
        if (!HasValue) return CurrencyMetadata.Empty;
        return KnownCurrencies.TryGetValue(_code!, out var meta) ? meta : CurrencyMetadata.Unlisted;
    }

    private readonly record struct CurrencyMetadata(string Symbol, string Name, int DecimalDigits, bool IsCrypto)
    {
        public static readonly CurrencyMetadata Empty = new(string.Empty, string.Empty, 2, false);

        /// <summary>A code read back by <see cref="FromStorage"/> that is not listed: 10.x's defaults.</summary>
        public static readonly CurrencyMetadata Unlisted = new(string.Empty, string.Empty, 2, false);
    }

    // ===== Predefined currencies =====

    /// <summary>United States Dollar.</summary>
    public static readonly Currency USD = new(skipValidation: true, "USD");
    /// <summary>Euro.</summary>
    public static readonly Currency EUR = new(skipValidation: true, "EUR");
    /// <summary>Polish Złoty.</summary>
    public static readonly Currency PLN = new(skipValidation: true, "PLN");
    /// <summary>British Pound Sterling.</summary>
    public static readonly Currency GBP = new(skipValidation: true, "GBP");
    /// <summary>Japanese Yen.</summary>
    public static readonly Currency JPY = new(skipValidation: true, "JPY");
    /// <summary>Swiss Franc.</summary>
    public static readonly Currency CHF = new(skipValidation: true, "CHF");
    /// <summary>Canadian Dollar.</summary>
    public static readonly Currency CAD = new(skipValidation: true, "CAD");
    /// <summary>Australian Dollar.</summary>
    public static readonly Currency AUD = new(skipValidation: true, "AUD");
    /// <summary>Czech Koruna.</summary>
    public static readonly Currency CZK = new(skipValidation: true, "CZK");
    /// <summary>Hungarian Forint.</summary>
    public static readonly Currency HUF = new(skipValidation: true, "HUF");
    /// <summary>Norwegian Krone.</summary>
    public static readonly Currency NOK = new(skipValidation: true, "NOK");
    /// <summary>Swedish Krona.</summary>
    public static readonly Currency SEK = new(skipValidation: true, "SEK");
    /// <summary>Danish Krone.</summary>
    public static readonly Currency DKK = new(skipValidation: true, "DKK");
    /// <summary>Chinese Yuan Renminbi.</summary>
    public static readonly Currency CNY = new(skipValidation: true, "CNY");
    /// <summary>Indian Rupee.</summary>
    public static readonly Currency INR = new(skipValidation: true, "INR");
    /// <summary>Russian Ruble.</summary>
    public static readonly Currency RUB = new(skipValidation: true, "RUB");
    /// <summary>Ukrainian Hryvnia.</summary>
    public static readonly Currency UAH = new(skipValidation: true, "UAH");
    /// <summary>Turkish Lira.</summary>
    public static readonly Currency TRY = new(skipValidation: true, "TRY");
    /// <summary>Brazilian Real.</summary>
    public static readonly Currency BRL = new(skipValidation: true, "BRL");
    /// <summary>Mexican Peso.</summary>
    public static readonly Currency MXN = new(skipValidation: true, "MXN");
    /// <summary>South Korean Won.</summary>
    public static readonly Currency KRW = new(skipValidation: true, "KRW");
    /// <summary>Singapore Dollar.</summary>
    public static readonly Currency SGD = new(skipValidation: true, "SGD");
    /// <summary>Hong Kong Dollar.</summary>
    public static readonly Currency HKD = new(skipValidation: true, "HKD");
    /// <summary>New Zealand Dollar.</summary>
    public static readonly Currency NZD = new(skipValidation: true, "NZD");
    /// <summary>South African Rand.</summary>
    public static readonly Currency ZAR = new(skipValidation: true, "ZAR");
    /// <summary>UAE Dirham.</summary>
    public static readonly Currency AED = new(skipValidation: true, "AED");
    /// <summary>Israeli New Shekel.</summary>
    public static readonly Currency ILS = new(skipValidation: true, "ILS");
    /// <summary>Romanian Leu.</summary>
    public static readonly Currency RON = new(skipValidation: true, "RON");
    /// <summary>Bulgarian Lev.</summary>
    public static readonly Currency BGN = new(skipValidation: true, "BGN");
    /// <summary>Thai Baht.</summary>
    public static readonly Currency THB = new(skipValidation: true, "THB");

    // ----- Crypto -----

    /// <summary>Bitcoin.</summary>
    public static readonly Currency BTC = new(skipValidation: true, "BTC");
    /// <summary>Ethereum.</summary>
    public static readonly Currency ETH = new(skipValidation: true, "ETH");
    /// <summary>Tether (USDT).</summary>
    public static readonly Currency USDT = new(skipValidation: true, "USDT");
    /// <summary>USD Coin.</summary>
    public static readonly Currency USDC = new(skipValidation: true, "USDC");
    /// <summary>Binance Coin.</summary>
    public static readonly Currency BNB = new(skipValidation: true, "BNB");
    /// <summary>Ripple.</summary>
    public static readonly Currency XRP = new(skipValidation: true, "XRP");
    /// <summary>Cardano.</summary>
    public static readonly Currency ADA = new(skipValidation: true, "ADA");
    /// <summary>Solana.</summary>
    public static readonly Currency SOL = new(skipValidation: true, "SOL");
    /// <summary>Dogecoin.</summary>
    public static readonly Currency DOGE = new(skipValidation: true, "DOGE");
    /// <summary>Polkadot.</summary>
    public static readonly Currency DOT = new(skipValidation: true, "DOT");
    /// <summary>Litecoin.</summary>
    public static readonly Currency LTC = new(skipValidation: true, "LTC");
    /// <summary>Polygon.</summary>
    public static readonly Currency MATIC = new(skipValidation: true, "MATIC");

    // The table in declaration order, which GetKnownCurrencies returns; a FrozenDictionary has no order.
    // Declared before KnownCurrencies, which is built from it (static fields initialize in text order).
    private static readonly KeyValuePair<string, CurrencyMetadata>[] KnownInOrder = [.. Table()];

    // Every validation and metadata read looks a code up here: frozen for the fastest ordinal lookup.
    private static readonly FrozenDictionary<string, CurrencyMetadata> KnownCurrencies =
        KnownInOrder.ToFrozenDictionary(StringComparer.Ordinal);

    private static Dictionary<string, CurrencyMetadata> Table() => new(StringComparer.Ordinal)
    {
        // ISO 4217 (list one, current). Where ISO gives no minor unit (metals, SDR, bond units) 2 is used.
        // Which side of the amount the symbol goes on is the culture's choice: see Format.
        ["AED"] = new("د.إ", "United Arab Emirates Dirham", 2, false),
        ["AFN"] = new(string.Empty, "Afghan Afghani", 2, false),
        ["ALL"] = new(string.Empty, "Albanian Lek", 2, false),
        ["AMD"] = new(string.Empty, "Armenian Dram", 2, false),
        ["AOA"] = new(string.Empty, "Angolan Kwanza", 2, false),
        ["ARS"] = new(string.Empty, "Argentine Peso", 2, false),
        ["AUD"] = new("A$", "Australian Dollar", 2, false),
        ["AWG"] = new(string.Empty, "Aruban Florin", 2, false),
        ["AZN"] = new("₼", "Azerbaijani Manat", 2, false),
        ["BAM"] = new(string.Empty, "Bosnia and Herzegovina Convertible Mark", 2, false),
        ["BBD"] = new(string.Empty, "Barbados Dollar", 2, false),
        ["BDT"] = new(string.Empty, "Bangladeshi Taka", 2, false),
        ["BGN"] = new("лв", "Bulgarian Lev", 2, false),
        ["BHD"] = new(string.Empty, "Bahraini Dinar", 3, false),
        ["BIF"] = new(string.Empty, "Burundian Franc", 0, false),
        ["BMD"] = new(string.Empty, "Bermudian Dollar", 2, false),
        ["BND"] = new(string.Empty, "Brunei Dollar", 2, false),
        ["BOB"] = new(string.Empty, "Bolivian Boliviano", 2, false),
        ["BOV"] = new(string.Empty, "Bolivian Mvdol", 2, false),
        ["BRL"] = new("R$", "Brazilian Real", 2, false),
        ["BSD"] = new(string.Empty, "Bahamian Dollar", 2, false),
        ["BTN"] = new(string.Empty, "Bhutanese Ngultrum", 2, false),
        ["BWP"] = new(string.Empty, "Botswana Pula", 2, false),
        ["BYN"] = new(string.Empty, "Belarusian Ruble", 2, false),
        ["BZD"] = new(string.Empty, "Belize Dollar", 2, false),
        ["CAD"] = new("C$", "Canadian Dollar", 2, false),
        ["CDF"] = new(string.Empty, "Congolese Franc", 2, false),
        ["CHE"] = new(string.Empty, "WIR Euro", 2, false),
        ["CHF"] = new("CHF", "Swiss Franc", 2, false),
        ["CHW"] = new(string.Empty, "WIR Franc", 2, false),
        ["CLF"] = new(string.Empty, "Chilean Unidad de Fomento", 4, false),
        ["CLP"] = new(string.Empty, "Chilean Peso", 0, false),
        ["CNY"] = new("¥", "Chinese Yuan Renminbi", 2, false),
        ["COP"] = new(string.Empty, "Colombian Peso", 2, false),
        ["COU"] = new(string.Empty, "Colombian Unidad de Valor Real", 2, false),
        ["CRC"] = new("₡", "Costa Rican Colón", 2, false),
        ["CUP"] = new(string.Empty, "Cuban Peso", 2, false),
        ["CVE"] = new(string.Empty, "Cape Verdean Escudo", 2, false),
        ["CZK"] = new("Kč", "Czech Koruna", 2, false),
        ["DJF"] = new(string.Empty, "Djiboutian Franc", 0, false),
        ["DKK"] = new("kr", "Danish Krone", 2, false),
        ["DOP"] = new(string.Empty, "Dominican Peso", 2, false),
        ["DZD"] = new(string.Empty, "Algerian Dinar", 2, false),
        ["EGP"] = new(string.Empty, "Egyptian Pound", 2, false),
        ["ERN"] = new(string.Empty, "Eritrean Nakfa", 2, false),
        ["ETB"] = new(string.Empty, "Ethiopian Birr", 2, false),
        ["EUR"] = new("€", "Euro", 2, false),
        ["FJD"] = new(string.Empty, "Fiji Dollar", 2, false),
        ["FKP"] = new(string.Empty, "Falkland Islands Pound", 2, false),
        ["GBP"] = new("£", "British Pound Sterling", 2, false),
        ["GEL"] = new("₾", "Georgian Lari", 2, false),
        ["GHS"] = new("₵", "Ghanaian Cedi", 2, false),
        ["GIP"] = new(string.Empty, "Gibraltar Pound", 2, false),
        ["GMD"] = new(string.Empty, "Gambian Dalasi", 2, false),
        ["GNF"] = new(string.Empty, "Guinean Franc", 0, false),
        ["GTQ"] = new(string.Empty, "Guatemalan Quetzal", 2, false),
        ["GYD"] = new(string.Empty, "Guyanese Dollar", 2, false),
        ["HKD"] = new("HK$", "Hong Kong Dollar", 2, false),
        ["HNL"] = new(string.Empty, "Honduran Lempira", 2, false),
        ["HTG"] = new(string.Empty, "Haitian Gourde", 2, false),
        ["HUF"] = new("Ft", "Hungarian Forint", 2, false),
        ["IDR"] = new(string.Empty, "Indonesian Rupiah", 2, false),
        ["ILS"] = new("₪", "Israeli New Shekel", 2, false),
        ["INR"] = new("₹", "Indian Rupee", 2, false),
        ["IQD"] = new(string.Empty, "Iraqi Dinar", 3, false),
        ["IRR"] = new(string.Empty, "Iranian Rial", 2, false),
        ["ISK"] = new(string.Empty, "Icelandic Króna", 0, false),
        ["JMD"] = new(string.Empty, "Jamaican Dollar", 2, false),
        ["JOD"] = new(string.Empty, "Jordanian Dinar", 3, false),
        ["JPY"] = new("¥", "Japanese Yen", 0, false),
        ["KES"] = new(string.Empty, "Kenyan Shilling", 2, false),
        ["KGS"] = new(string.Empty, "Kyrgyzstani Som", 2, false),
        ["KHR"] = new(string.Empty, "Cambodian Riel", 2, false),
        ["KMF"] = new(string.Empty, "Comorian Franc", 0, false),
        ["KPW"] = new(string.Empty, "North Korean Won", 2, false),
        ["KRW"] = new("₩", "South Korean Won", 0, false),
        ["KWD"] = new(string.Empty, "Kuwaiti Dinar", 3, false),
        ["KYD"] = new(string.Empty, "Cayman Islands Dollar", 2, false),
        ["KZT"] = new("₸", "Kazakhstani Tenge", 2, false),
        ["LAK"] = new("₭", "Lao Kip", 2, false),
        ["LBP"] = new(string.Empty, "Lebanese Pound", 2, false),
        ["LKR"] = new(string.Empty, "Sri Lankan Rupee", 2, false),
        ["LRD"] = new(string.Empty, "Liberian Dollar", 2, false),
        ["LSL"] = new(string.Empty, "Lesotho Loti", 2, false),
        ["LYD"] = new(string.Empty, "Libyan Dinar", 3, false),
        ["MAD"] = new(string.Empty, "Moroccan Dirham", 2, false),
        ["MDL"] = new(string.Empty, "Moldovan Leu", 2, false),
        ["MGA"] = new(string.Empty, "Malagasy Ariary", 2, false),
        ["MKD"] = new(string.Empty, "Macedonian Denar", 2, false),
        ["MMK"] = new(string.Empty, "Myanmar Kyat", 2, false),
        ["MNT"] = new("₮", "Mongolian Tögrög", 2, false),
        ["MOP"] = new(string.Empty, "Macanese Pataca", 2, false),
        ["MRU"] = new(string.Empty, "Mauritanian Ouguiya", 2, false),
        ["MUR"] = new(string.Empty, "Mauritian Rupee", 2, false),
        ["MVR"] = new(string.Empty, "Maldivian Rufiyaa", 2, false),
        ["MWK"] = new(string.Empty, "Malawian Kwacha", 2, false),
        ["MXN"] = new("$", "Mexican Peso", 2, false),
        ["MXV"] = new(string.Empty, "Mexican Unidad de Inversión", 2, false),
        ["MYR"] = new(string.Empty, "Malaysian Ringgit", 2, false),
        ["MZN"] = new(string.Empty, "Mozambican Metical", 2, false),
        ["NAD"] = new(string.Empty, "Namibian Dollar", 2, false),
        ["NGN"] = new("₦", "Nigerian Naira", 2, false),
        ["NIO"] = new(string.Empty, "Nicaraguan Córdoba", 2, false),
        ["NOK"] = new("kr", "Norwegian Krone", 2, false),
        ["NPR"] = new(string.Empty, "Nepalese Rupee", 2, false),
        ["NZD"] = new("NZ$", "New Zealand Dollar", 2, false),
        ["OMR"] = new(string.Empty, "Omani Rial", 3, false),
        ["PAB"] = new(string.Empty, "Panamanian Balboa", 2, false),
        ["PEN"] = new(string.Empty, "Peruvian Sol", 2, false),
        ["PGK"] = new(string.Empty, "Papua New Guinean Kina", 2, false),
        ["PHP"] = new("₱", "Philippine Peso", 2, false),
        ["PKR"] = new(string.Empty, "Pakistani Rupee", 2, false),
        ["PLN"] = new("zł", "Polish Złoty", 2, false),
        ["PYG"] = new("₲", "Paraguayan Guaraní", 0, false),
        ["QAR"] = new(string.Empty, "Qatari Riyal", 2, false),
        ["RON"] = new("lei", "Romanian Leu", 2, false),
        ["RSD"] = new(string.Empty, "Serbian Dinar", 2, false),
        ["RUB"] = new("₽", "Russian Ruble", 2, false),
        ["RWF"] = new(string.Empty, "Rwandan Franc", 0, false),
        ["SAR"] = new(string.Empty, "Saudi Riyal", 2, false),
        ["SBD"] = new(string.Empty, "Solomon Islands Dollar", 2, false),
        ["SCR"] = new(string.Empty, "Seychellois Rupee", 2, false),
        ["SDG"] = new(string.Empty, "Sudanese Pound", 2, false),
        ["SEK"] = new("kr", "Swedish Krona", 2, false),
        ["SGD"] = new("S$", "Singapore Dollar", 2, false),
        ["SHP"] = new(string.Empty, "Saint Helena Pound", 2, false),
        ["SLE"] = new(string.Empty, "Sierra Leonean Leone", 2, false),
        ["SOS"] = new(string.Empty, "Somali Shilling", 2, false),
        ["SRD"] = new(string.Empty, "Surinamese Dollar", 2, false),
        ["SSP"] = new(string.Empty, "South Sudanese Pound", 2, false),
        ["STN"] = new(string.Empty, "São Tomé and Príncipe Dobra", 2, false),
        ["SVC"] = new(string.Empty, "Salvadoran Colón", 2, false),
        ["SYP"] = new(string.Empty, "Syrian Pound", 2, false),
        ["SZL"] = new(string.Empty, "Eswatini Lilangeni", 2, false),
        ["THB"] = new("฿", "Thai Baht", 2, false),
        ["TJS"] = new(string.Empty, "Tajikistani Somoni", 2, false),
        ["TMT"] = new(string.Empty, "Turkmenistan Manat", 2, false),
        ["TND"] = new(string.Empty, "Tunisian Dinar", 3, false),
        ["TOP"] = new(string.Empty, "Tongan Paʻanga", 2, false),
        ["TRY"] = new("₺", "Turkish Lira", 2, false),
        ["TTD"] = new(string.Empty, "Trinidad and Tobago Dollar", 2, false),
        ["TWD"] = new(string.Empty, "New Taiwan Dollar", 2, false),
        ["TZS"] = new(string.Empty, "Tanzanian Shilling", 2, false),
        ["UAH"] = new("₴", "Ukrainian Hryvnia", 2, false),
        ["UGX"] = new(string.Empty, "Ugandan Shilling", 0, false),
        ["USD"] = new("$", "United States Dollar", 2, false),
        ["USN"] = new(string.Empty, "United States Dollar (Next day)", 2, false),
        ["UYI"] = new(string.Empty, "Uruguay Peso en Unidades Indexadas", 0, false),
        ["UYU"] = new(string.Empty, "Uruguayan Peso", 2, false),
        ["UYW"] = new(string.Empty, "Uruguayan Unidad Previsional", 4, false),
        ["UZS"] = new(string.Empty, "Uzbekistani Som", 2, false),
        ["VED"] = new(string.Empty, "Venezuelan Bolívar Digital", 2, false),
        ["VES"] = new(string.Empty, "Venezuelan Bolívar Soberano", 2, false),
        ["VND"] = new("₫", "Vietnamese Đồng", 0, false),
        ["VUV"] = new(string.Empty, "Vanuatu Vatu", 0, false),
        ["WST"] = new(string.Empty, "Samoan Tālā", 2, false),
        ["XAF"] = new(string.Empty, "Central African CFA Franc", 0, false),
        ["XAG"] = new(string.Empty, "Silver (one troy ounce)", 2, false),
        ["XAU"] = new(string.Empty, "Gold (one troy ounce)", 2, false),
        ["XBA"] = new(string.Empty, "European Composite Unit", 2, false),
        ["XBB"] = new(string.Empty, "European Monetary Unit", 2, false),
        ["XBC"] = new(string.Empty, "European Unit of Account 9", 2, false),
        ["XBD"] = new(string.Empty, "European Unit of Account 17", 2, false),
        ["XCD"] = new(string.Empty, "East Caribbean Dollar", 2, false),
        ["XCG"] = new(string.Empty, "Caribbean Guilder", 2, false),
        ["XDR"] = new(string.Empty, "Special Drawing Rights", 2, false),
        ["XOF"] = new(string.Empty, "West African CFA Franc", 0, false),
        ["XPD"] = new(string.Empty, "Palladium (one troy ounce)", 2, false),
        ["XPF"] = new(string.Empty, "CFP Franc", 0, false),
        ["XPT"] = new(string.Empty, "Platinum (one troy ounce)", 2, false),
        ["XSU"] = new(string.Empty, "Sucre", 2, false),
        ["XUA"] = new(string.Empty, "ADB Unit of Account", 2, false),
        ["YER"] = new(string.Empty, "Yemeni Rial", 2, false),
        ["ZAR"] = new("R", "South African Rand", 2, false),
        ["ZMW"] = new(string.Empty, "Zambian Kwacha", 2, false),
        ["ZWG"] = new(string.Empty, "Zimbabwe Gold", 2, false),

        // ISO 4217 codes withdrawn since 2010, still met in stored data and old feeds.
        ["ANG"] = new(string.Empty, "Netherlands Antillean Guilder", 2, false),
        ["BYR"] = new(string.Empty, "Belarusian Ruble (2000–2016)", 0, false),
        ["CUC"] = new(string.Empty, "Cuban Convertible Peso", 2, false),
        ["EEK"] = new(string.Empty, "Estonian Kroon", 2, false),
        ["HRK"] = new(string.Empty, "Croatian Kuna", 2, false),
        ["LTL"] = new(string.Empty, "Lithuanian Litas", 2, false),
        ["LVL"] = new(string.Empty, "Latvian Lats", 2, false),
        ["MRO"] = new(string.Empty, "Mauritanian Ouguiya (1973–2017)", 2, false),
        ["SLL"] = new(string.Empty, "Sierra Leonean Leone (1964–2022)", 2, false),
        ["STD"] = new(string.Empty, "São Tomé and Príncipe Dobra (1977–2017)", 2, false),
        ["VEF"] = new(string.Empty, "Venezuelan Bolívar Fuerte", 2, false),
        ["ZWL"] = new(string.Empty, "Zimbabwean Dollar", 2, false),

        // Not ISO 4217, but the market standard for the offshore yuan.
        ["CNH"] = new("¥", "Chinese Yuan Renminbi (offshore)", 2, false),

        // Crypto - dedicated symbols when standardised, the ticker otherwise; digits = the chain's base unit
        ["BTC"] = new("₿", "Bitcoin", 8, true),
        ["ETH"] = new("Ξ", "Ethereum", 18, true),
        ["LTC"] = new("Ł", "Litecoin", 8, true),
        ["DOGE"] = new("Ð", "Dogecoin", 8, true),
        ["USDT"] = new(string.Empty, "Tether", 6, true),
        ["USDC"] = new(string.Empty, "USD Coin", 6, true),
        ["BNB"] = new(string.Empty, "Binance Coin", 8, true),
        ["XRP"] = new(string.Empty, "Ripple", 6, true),
        ["ADA"] = new(string.Empty, "Cardano", 6, true),
        ["SOL"] = new(string.Empty, "Solana", 9, true),
        ["DOT"] = new(string.Empty, "Polkadot", 10, true),
        ["MATIC"] = new(string.Empty, "Polygon", 18, true),
        ["POL"] = new(string.Empty, "Polygon Ecosystem Token", 18, true),
        ["BCH"] = new(string.Empty, "Bitcoin Cash", 8, true),
        ["XLM"] = new(string.Empty, "Stellar", 7, true),
        ["DASH"] = new(string.Empty, "Dash", 8, true),
        ["TRX"] = new(string.Empty, "TRON", 6, true),
        ["TON"] = new(string.Empty, "Toncoin", 9, true),
        ["AVAX"] = new(string.Empty, "Avalanche", 18, true),
        ["LINK"] = new(string.Empty, "Chainlink", 18, true),
        ["XMR"] = new(string.Empty, "Monero", 12, true),
        ["ETC"] = new(string.Empty, "Ethereum Classic", 18, true),
        ["ATOM"] = new(string.Empty, "Cosmos", 6, true),
        ["XTZ"] = new(string.Empty, "Tezos", 6, true),
        ["SHIB"] = new(string.Empty, "Shiba Inu", 18, true),
        ["DAI"] = new(string.Empty, "Dai", 18, true),
        ["WBTC"] = new(string.Empty, "Wrapped Bitcoin", 8, true),
    };
}

/// <summary>
/// JSON converter for <see cref="Currency"/>. Serializes as the alphabetic code (e.g., "USD").
/// Accepts strings on read; returns <see cref="Currency.Empty"/> for null or invalid values.
/// </summary>
/// <remarks>See <see cref="ValueObjectJsonConverter{T}"/>. Strict like <see cref="Currency.TryCreate"/>:
/// a stored code that is no longer listed is read through <see cref="Currency.FromStorage"/>, not JSON.</remarks>
public sealed class CurrencyJsonConverter : ValueObjectJsonConverter<Currency>;
