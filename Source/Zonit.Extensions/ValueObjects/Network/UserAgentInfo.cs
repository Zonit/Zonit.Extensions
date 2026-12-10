namespace Zonit.Extensions;

/// <summary>
/// What a <see cref="UserAgent"/> says about its client, from <see cref="UserAgent.GetInfo"/>. Holds only
/// what stays reliable now that browsers reduce their user agents: no OS version, no device model, no
/// minor browser version.
/// </summary>
/// <remarks>
/// <para>Every field is read from what the client declares. A bot that copies a browser's user agent
/// reports that browser's device, OS and browser, and is a bot only if it also names itself.</para>
/// <para><c>default(UserAgentInfo)</c> — what <see cref="UserAgent.Empty"/> gives — is unknown device and
/// OS, empty <see cref="Browser"/>, and no app, bot or WebView.</para>
/// </remarks>
public readonly record struct UserAgentInfo
{
    private readonly string? _browser;

    /// <summary>Desktop, mobile phone or tablet; <see cref="UserAgentDevice.Unknown"/> when the header does not say.</summary>
    public UserAgentDevice Device { get; init; }

    /// <summary>
    /// The operating-system family, without a version (browsers freeze or omit it). An iPad in desktop
    /// mode — the iPadOS default — sends a macOS user agent and reads as <see cref="UserAgentOs.MacOS"/>.
    /// </summary>
    public UserAgentOs Os { get; init; }

    /// <summary>
    /// The browser family: <c>"Chrome"</c>, <c>"Edge"</c>, <c>"Firefox"</c>, <c>"Safari"</c>,
    /// <c>"Opera"</c>, <c>"Opera Mini"</c>, <c>"Samsung Internet"</c>, <c>"Yandex Browser"</c>,
    /// <c>"Vivaldi"</c>, <c>"UC Browser"</c>, <c>"DuckDuckGo"</c> or <c>"Internet Explorer"</c>. Never
    /// null: an unrecognized browser, or a client that is no browser at all, is <see cref="string.Empty"/>.
    /// </summary>
    /// <remarks>
    /// Chrome, Firefox and Edge on iOS report their own family (from <c>CriOS</c>, <c>FxiOS</c>,
    /// <c>EdgiOS</c>), although every iOS browser runs WebKit. An Android WebView reports <c>"Chrome"</c>
    /// (its engine) with <see cref="IsWebView"/> set; an iOS WebView usually carries no browser token and
    /// reports <see cref="string.Empty"/>. Brave and Arc send Chrome's user agent and read as Chrome.
    /// </remarks>
    public string Browser
    {
        get => _browser ?? string.Empty;
        init => _browser = string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>The browser's major version (<c>131</c> for <c>Chrome/131.0.0.0</c>); null when unknown.</summary>
    public int? BrowserVersion { get; init; }

    /// <summary>
    /// The app whose in-app browser sent the request: <c>"Facebook"</c>, <c>"Messenger"</c>,
    /// <c>"Instagram"</c>, <c>"TikTok"</c>, <c>"LinkedIn"</c>, <c>"Snapchat"</c>, <c>"Pinterest"</c>,
    /// <c>"Twitter"</c>, <c>"WeChat"</c>, <c>"LINE"</c> or <c>"Google"</c> (the Google app); null when none.
    /// </summary>
    public string? App { get; init; }

    /// <summary>
    /// The name a bot gives itself (<c>"Googlebot"</c>, <c>"GPTBot"</c>, <c>"curl"</c>,
    /// <c>"HeadlessChrome"</c>); null for anything that does not declare itself a bot.
    /// </summary>
    /// <remarks>
    /// Known names come from a compiled-in list, spelled as the vendor spells them. Otherwise a product
    /// token containing <c>bot</c>, <c>crawler</c>, <c>spider</c> or <c>scraper</c> gives its own name.
    /// Only self-declared bots are found: one that sends a browser's user agent is not a bot here.
    /// </remarks>
    public string? Bot { get; init; }

    /// <summary>True when <see cref="Bot"/> is set.</summary>
    public bool IsBot => Bot is not null;

    /// <summary>
    /// True for an embedded browser: an Android WebView (<c>; wv</c>), an iOS WebView (WebKit without a
    /// <c>Safari/</c> token), or any in-app browser (<see cref="App"/> is set). An app that opens links in
    /// <c>SFSafariViewController</c> or a Custom Tab sends the real browser's user agent and is not seen.
    /// </summary>
    public bool IsWebView { get; init; }
}

/// <summary>
/// The kind of device a <see cref="UserAgent"/> declares. Named with the <c>UserAgent</c> prefix so it does
/// not collide with the many <c>DeviceType</c> enums in consumer code and UI frameworks.
/// </summary>
public enum UserAgentDevice
{
    /// <summary>The header does not say (an HTTP client, most bots).</summary>
    Unknown = 0,

    /// <summary>A desktop or laptop: Windows, macOS, Linux, ChromeOS — and an iPad in desktop mode.</summary>
    Desktop = 1,

    /// <summary>A phone.</summary>
    Mobile = 2,

    /// <summary>A tablet: an iPad in mobile mode, or Android without the <c>Mobile</c> token.</summary>
    Tablet = 3,
}

/// <summary>
/// The operating-system family a <see cref="UserAgent"/> declares, without a version. Named with the
/// <c>UserAgent</c> prefix so it does not collide with <see cref="OperatingSystem"/>; members are spelled
/// like <see cref="OperatingSystem.IsMacOS"/> and <see cref="OperatingSystem.IsIOS"/>.
/// </summary>
/// <remarks>
/// <see cref="Enum.ToString()"/> gives the identifier (<c>"IOS"</c>, <c>"MacOS"</c>), not a display name.
/// </remarks>
public enum UserAgentOs
{
    /// <summary>Not declared, or a family not listed here (BSD, Tizen, KaiOS, game consoles other than Xbox).</summary>
    Unknown = 0,

    /// <summary>Windows, including Xbox and the retired Windows Phone.</summary>
    Windows = 1,

    /// <summary>macOS. Also an iPad in desktop mode, which sends a macOS user agent.</summary>
    MacOS = 2,

    /// <summary>iOS and iPadOS in mobile mode: iPhone, iPod touch, iPad.</summary>
    IOS = 3,

    /// <summary>Android, including WebViews and in-app browsers on it.</summary>
    Android = 4,

    /// <summary>Linux desktop distributions (Android and ChromeOS are reported as themselves).</summary>
    Linux = 5,

    /// <summary>ChromeOS (<c>CrOS</c>).</summary>
    ChromeOS = 6,
}
