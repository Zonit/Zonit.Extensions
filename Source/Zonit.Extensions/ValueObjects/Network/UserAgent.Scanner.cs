using System.Buffers;

namespace Zonit.Extensions;

public readonly partial struct UserAgent
{
    /// <summary>
    /// The hand-written scanner behind <see cref="GetInfo"/>. One pass over the top-level product tokens
    /// (<c>Name/Version</c>), the first comment (the platform: <c>(Windows NT 10.0; Win64; x64)</c>) and any
    /// bracket block (<c>[FBAN/FBIOS;…]</c>); then one <see cref="SearchValues{T}"/> pass for known bots.
    /// No regex, nothing reflective, and every name it returns is a string literal, so a known user agent
    /// is scanned without allocating.
    /// </summary>
    private static class Scanner
    {
        // Browser precedence, lowest wins. Edge, Opera, Samsung Internet and the others all also send
        // "Chrome/" (and Chrome sends "Safari/"), so the more specific token must outrank the generic one
        // whatever its position. Safari has no rank: it is what is left when nothing else claimed the UA.
        private const int RankEdge = 0;
        private const int RankOpera = 1;
        private const int RankSamsung = 2;
        private const int RankYandex = 3;
        private const int RankVivaldi = 4;
        private const int RankUC = 5;
        private const int RankDuckDuckGo = 6;
        private const int RankIOSShell = 7;   // CriOS, FxiOS: Chrome and Firefox on iOS
        private const int RankFirefox = 8;
        private const int RankChrome = 9;
        private const int RankIE = 10;
        private const int RankNone = int.MaxValue;

        public static UserAgentInfo Scan(ReadOnlySpan<char> ua)
        {
            var rank = RankNone;
            var browser = string.Empty;
            int? major = null;
            int? safariMajor = null;
            var hasVersion = false;
            var hasSafari = false;
            var hasChrome = false;
            var mobile = false;
            var engine = false;
            var platform = Marks.None;
            var sawComment = false;
            string? app = null;

            var rest = ua;
            while (true)
            {
                var start = rest.IndexOfAnyExcept(' ');
                if (start < 0)
                    break;

                rest = rest[start..];

                var open = rest[0];
                if (open is '(' or '[')
                {
                    var close = rest.IndexOf(open == '(' ? ')' : ']');
                    var block = close < 0 ? rest[1..] : rest[1..close];

                    if (open == '[')
                    {
                        app ??= ReadAppBlock(block);
                    }
                    else if (!sawComment)
                    {
                        // Only the first comment describes the platform; later ones are
                        // "(KHTML, like Gecko)" or a bot's "(compatible; …)".
                        sawComment = true;
                        platform = ReadPlatform(block, ref rank, ref browser, ref major);
                    }

                    if (close < 0)
                        break;

                    rest = rest[(close + 1)..];
                    continue;
                }

                var end = rest.IndexOfAny(' ', '(', '[');
                var token = end < 0 ? rest : rest[..end];
                rest = end < 0 ? default : rest[end..];

                var slash = token.IndexOf('/');
                var name = slash < 0 ? token : token[..slash];
                var version = slash < 0 ? default : token[(slash + 1)..];

                switch (name)
                {
                    case "Edg":
                    case "EdgA":
                    case "EdgiOS":
                    case "Edge":
                        Offer(RankEdge, "Edge", version, ref rank, ref browser, ref major);
                        break;
                    case "OPR":
                    case "OPiOS":
                    case "OPT":
                        Offer(RankOpera, "Opera", version, ref rank, ref browser, ref major);
                        break;
                    case "SamsungBrowser":
                        Offer(RankSamsung, "Samsung Internet", version, ref rank, ref browser, ref major);
                        break;
                    case "YaBrowser":
                        Offer(RankYandex, "Yandex Browser", version, ref rank, ref browser, ref major);
                        break;
                    case "Vivaldi":
                        Offer(RankVivaldi, "Vivaldi", version, ref rank, ref browser, ref major);
                        break;
                    case "UCBrowser":
                        Offer(RankUC, "UC Browser", version, ref rank, ref browser, ref major);
                        break;
                    case "DuckDuckGo":
                    case "Ddg":
                        Offer(RankDuckDuckGo, "DuckDuckGo", version, ref rank, ref browser, ref major);
                        break;
                    case "CriOS":
                        Offer(RankIOSShell, "Chrome", version, ref rank, ref browser, ref major);
                        break;
                    case "FxiOS":
                        Offer(RankIOSShell, "Firefox", version, ref rank, ref browser, ref major);
                        break;
                    case "Firefox":
                        Offer(RankFirefox, "Firefox", version, ref rank, ref browser, ref major);
                        break;
                    case "Chrome":
                        hasChrome = true;
                        Offer(RankChrome, "Chrome", version, ref rank, ref browser, ref major);
                        break;
                    case "HeadlessChrome":
                        Offer(RankChrome, "Chrome", version, ref rank, ref browser, ref major);
                        break;
                    case "Version":
                        hasVersion = true;
                        safariMajor = Major(version);
                        break;
                    case "Safari":
                        // "Safari/604.1", not LINE's bare "Safari Line/13.10".
                        hasSafari |= slash >= 0;
                        break;
                    case "Mobile":
                        mobile = true;
                        break;
                    case "AppleWebKit":
                    case "Gecko":
                        engine = true;
                        break;

                    // In-app browsers that announce themselves with a top-level token.
                    case "Instagram":
                        app ??= "Instagram";
                        break;
                    case "FBAN":
                    case "FBAV":
                    case "FB_IAB":
                        // Facebook's block without its brackets: "FBAN/FBIOS;FBAV/…".
                        app ??= ReadAppBlock(token);
                        break;
                    case "LinkedInApp":
                        app ??= "LinkedIn";
                        break;
                    case "Snapchat":
                        app ??= "Snapchat";
                        break;
                    case "Twitter":
                    case "TwitterAndroid":
                        app ??= "Twitter";
                        break;
                    case "MicroMessenger":
                        app ??= "WeChat";
                        break;
                    case "Line":
                        app ??= "LINE";
                        break;
                    case "GSA":
                        app ??= "Google";
                        break;
                    case "TikTok":
                        app ??= "TikTok";
                        break;
                    default:
                        // TikTok: "musical_ly_32.5.0" on iOS, "trill_320405" on Android.
                        if (app is null && (name.StartsWith("musical_ly", StringComparison.Ordinal) || name.StartsWith("trill_", StringComparison.Ordinal)))
                            app = "TikTok";
                        break;
                }
            }

            var os = (platform & Marks.Windows) != 0 ? UserAgentOs.Windows
                : (platform & (Marks.IPhone | Marks.IPad)) != 0 ? UserAgentOs.IOS
                : (platform & Marks.Android) != 0 ? UserAgentOs.Android
                : (platform & Marks.CrOS) != 0 ? UserAgentOs.ChromeOS
                : (platform & Marks.Macintosh) != 0 ? UserAgentOs.MacOS
                : (platform & Marks.Linux) != 0 ? UserAgentOs.Linux
                : UserAgentOs.Unknown;

            // Safari is only Safari when nothing more specific claimed the UA and it runs on an Apple OS
            // (the pre-Chrome Android browser also sent "Version/4.0 … Safari/").
            if (rank == RankNone && hasVersion && hasSafari && os is UserAgentOs.IOS or UserAgentOs.MacOS)
            {
                browser = "Safari";
                major = safariMajor;
            }

            mobile |= (platform & Marks.Mobile) != 0;

            var device = os switch
            {
                UserAgentOs.IOS => (platform & Marks.IPad) != 0 ? UserAgentDevice.Tablet : UserAgentDevice.Mobile,
                UserAgentOs.Android => (platform & Marks.Tablet) != 0 ? UserAgentDevice.Tablet
                    : mobile ? UserAgentDevice.Mobile
                    : engine ? UserAgentDevice.Tablet       // Chrome's rule: an Android tablet omits "Mobile".
                    : UserAgentDevice.Unknown,              // e.g. Dalvik, an app's HTTP client.
                UserAgentOs.Windows => (platform & Marks.WindowsPhone) != 0 ? UserAgentDevice.Mobile : UserAgentDevice.Desktop,
                UserAgentOs.MacOS or UserAgentOs.ChromeOS => UserAgentDevice.Desktop,
                UserAgentOs.Linux => mobile ? UserAgentDevice.Mobile : UserAgentDevice.Desktop,
                _ => mobile ? UserAgentDevice.Mobile : UserAgentDevice.Unknown,
            };

            var webView = app is not null || os switch
            {
                // "; wv" since Android 5; before that, "Version/4.0" next to a plain Chrome token.
                UserAgentOs.Android => (platform & Marks.WebView) != 0 || (hasVersion && hasChrome && rank == RankChrome),
                // Every iOS browser sends "Safari/"; WKWebView does not.
                UserAgentOs.IOS => engine && !hasSafari,
                _ => false,
            };

            return new UserAgentInfo
            {
                Device = device,
                Os = os,
                Browser = browser,
                BrowserVersion = major,
                App = app,
                Bot = FindKnownBot(ua) ?? FindSelfDeclaredBot(ua),
                IsWebView = webView,
            };
        }

        private static void Offer(int candidate, string name, ReadOnlySpan<char> version, ref int rank, ref string browser, ref int? major)
        {
            if (candidate >= rank)
                return;

            rank = candidate;
            browser = name;
            major = Major(version);
        }

        /// <summary>Leading decimal digits of a version (<c>"131.0.6778.73"</c> → 131); null if none or absurdly long.</summary>
        private static int? Major(ReadOnlySpan<char> version)
        {
            var value = 0;
            var digits = 0;

            while (digits < version.Length && char.IsAsciiDigit(version[digits]))
            {
                if (digits == 9)
                    return null;

                value = (value * 10) + (version[digits] - '0');
                digits++;
            }

            return digits == 0 ? null : value;
        }

        [Flags]
        private enum Marks
        {
            None = 0,
            Windows = 1 << 0,
            WindowsPhone = 1 << 1,
            IPhone = 1 << 2,
            IPad = 1 << 3,
            Android = 1 << 4,
            CrOS = 1 << 5,
            Macintosh = 1 << 6,
            Linux = 1 << 7,
            Mobile = 1 << 8,
            Tablet = 1 << 9,
            WebView = 1 << 10,
            Trident = 1 << 11,
        }

        /// <summary>
        /// Reads the platform comment item by item: <c>"Linux; Android 14; SM-S918B Build/UP1A; wv"</c>.
        /// Internet Explorer and Opera Mini name themselves here rather than in a product token.
        /// </summary>
        private static Marks ReadPlatform(ReadOnlySpan<char> comment, ref int rank, ref string browser, ref int? major)
        {
            var marks = Marks.None;
            int? rv = null;
            var msie = false;

            foreach (var range in comment.Split(';'))
            {
                var item = comment[range].Trim(' ');
                if (item.IsEmpty)
                    continue;

                var wordEnd = item.IndexOfAny(' ', '/');
                var word = wordEnd < 0 ? item : item[..wordEnd];

                switch (word)
                {
                    case "Windows":
                        marks |= item.StartsWith("Windows Phone", StringComparison.Ordinal) ? Marks.Windows | Marks.WindowsPhone : Marks.Windows;
                        break;
                    case "iPhone":
                    case "iPod":
                        marks |= Marks.IPhone;
                        break;
                    case "iPad":
                        marks |= Marks.IPad;
                        break;
                    case "Android":
                        marks |= Marks.Android;
                        break;
                    case "CrOS":
                        marks |= Marks.CrOS;
                        break;
                    case "Macintosh":
                        marks |= Marks.Macintosh;
                        break;
                    case "Linux":
                        marks |= Marks.Linux;
                        break;
                    case "Mobile":
                        marks |= Marks.Mobile;
                        break;
                    case "Tablet":
                        marks |= Marks.Tablet;
                        break;
                    case "wv":
                        marks |= Marks.WebView;
                        break;
                    case "Trident":
                        marks |= Marks.Trident;
                        break;
                    case "MSIE":
                        msie = true;
                        Offer(RankIE, "Internet Explorer", item[word.Length..].TrimStart(' '), ref rank, ref browser, ref major);
                        break;
                    case "Opera":
                        if (item.StartsWith("Opera Mini/", StringComparison.Ordinal))
                            Offer(RankOpera, "Opera Mini", item["Opera Mini/".Length..], ref rank, ref browser, ref major);
                        break;
                    default:
                        if (item.StartsWith("rv:", StringComparison.Ordinal))
                            rv = Major(item[3..]);
                        break;
                }
            }

            // IE 11 dropped "MSIE" and says "Trident/7.0; rv:11.0" instead.
            if ((marks & Marks.Trident) != 0 && !msie && rv is not null && rank == RankNone)
            {
                rank = RankIE;
                browser = "Internet Explorer";
                major = rv;
            }

            return marks;
        }

        /// <summary>A bracket block: Facebook's <c>[FBAN/FBIOS;FBAV/…]</c>, <c>[LinkedInApp]</c>, <c>[Pinterest/iOS]</c>.</summary>
        private static string? ReadAppBlock(ReadOnlySpan<char> block)
        {
            foreach (var range in block.Split(';'))
            {
                var item = block[range];
                var slash = item.IndexOf('/');
                var key = slash < 0 ? item : item[..slash];
                var value = slash < 0 ? default : item[(slash + 1)..];

                switch (key)
                {
                    case "FBAN":
                        return value.StartsWith("Messenger", StringComparison.Ordinal) ? "Messenger" : "Facebook";
                    case "FB_IAB":
                        return value.StartsWith("Orca-Android", StringComparison.Ordinal) || value.StartsWith("MESSENGER", StringComparison.Ordinal)
                            ? "Messenger"
                            : "Facebook";
                    case "FBAV":
                        return "Facebook";
                    case "LinkedInApp":
                        return "LinkedIn";
                    case "Pinterest":
                        return "Pinterest";
                }
            }

            return null;
        }

        // ===== Bots =====

        /// <summary>
        /// Self-declared bots, matched case-insensitively at the start of a word (so <c>"curl/"</c> does
        /// not match inside <c>"libcurl/"</c>). The name is the vendor's own spelling of the token. When
        /// several appear, the first by position wins (<c>"TelegramBot (like TwitterBot)"</c> is Telegram).
        /// </summary>
        private static readonly (string Token, string Name)[] KnownBots =
        [
            // Search engines
            ("Googlebot", "Googlebot"),
            ("Google-InspectionTool", "Google-InspectionTool"),
            ("GoogleOther", "GoogleOther"),
            ("AdsBot-Google", "AdsBot-Google"),
            ("Mediapartners-Google", "Mediapartners-Google"),
            ("Storebot-Google", "Storebot-Google"),
            ("APIs-Google", "APIs-Google"),
            ("FeedFetcher-Google", "FeedFetcher-Google"),
            ("bingbot", "bingbot"),
            ("BingPreview", "BingPreview"),
            ("adidxbot", "adidxbot"),
            ("Applebot", "Applebot"),
            ("DuckDuckBot", "DuckDuckBot"),
            ("YandexBot", "YandexBot"),
            ("YandexMobileBot", "YandexMobileBot"),
            ("YandexImages", "YandexImages"),
            ("Baiduspider", "Baiduspider"),
            ("Slurp", "Slurp"),
            ("PetalBot", "PetalBot"),
            ("Sogou", "Sogou"),
            ("SeznamBot", "SeznamBot"),
            ("Yeti/", "Yeti"),

            // AI crawlers and assistants
            ("GPTBot", "GPTBot"),
            ("ChatGPT-User", "ChatGPT-User"),
            ("OAI-SearchBot", "OAI-SearchBot"),
            ("ClaudeBot", "ClaudeBot"),
            ("Claude-User", "Claude-User"),
            ("Claude-SearchBot", "Claude-SearchBot"),
            ("anthropic-ai", "anthropic-ai"),
            ("PerplexityBot", "PerplexityBot"),
            ("Perplexity-User", "Perplexity-User"),
            ("CCBot", "CCBot"),
            ("Bytespider", "Bytespider"),
            ("Amazonbot", "Amazonbot"),
            ("meta-externalagent", "meta-externalagent"),
            ("meta-externalfetcher", "meta-externalfetcher"),
            ("cohere-ai", "cohere-ai"),
            ("Diffbot", "Diffbot"),
            ("MistralAI-User", "MistralAI-User"),
            ("DuckAssistBot", "DuckAssistBot"),
            ("YouBot", "YouBot"),

            // Link-preview bots
            ("facebookexternalhit", "facebookexternalhit"),
            ("facebookcatalog", "facebookcatalog"),
            ("Twitterbot", "Twitterbot"),
            ("LinkedInBot", "LinkedInBot"),
            ("Slackbot", "Slackbot"),
            ("Slack-ImgProxy", "Slack-ImgProxy"),
            ("WhatsApp", "WhatsApp"),
            ("TelegramBot", "TelegramBot"),
            ("Discordbot", "Discordbot"),
            ("Pinterestbot", "Pinterestbot"),
            ("redditbot", "redditbot"),
            ("SkypeUriPreview", "SkypeUriPreview"),
            ("vkShare", "vkShare"),
            ("Embedly", "Embedly"),
            ("Iframely", "Iframely"),
            ("Mastodon/", "Mastodon"),

            // SEO crawlers
            ("AhrefsBot", "AhrefsBot"),
            ("AhrefsSiteAudit", "AhrefsSiteAudit"),
            ("SemrushBot", "SemrushBot"),
            ("SiteAuditBot", "SiteAuditBot"),
            ("MJ12bot", "MJ12bot"),
            ("DotBot", "DotBot"),
            ("rogerbot", "rogerbot"),
            ("Screaming Frog SEO Spider", "Screaming Frog SEO Spider"),
            ("serpstatbot", "serpstatbot"),
            ("DataForSeoBot", "DataForSeoBot"),
            ("BLEXBot", "BLEXBot"),
            ("Barkrowler", "Barkrowler"),

            // Uptime monitors
            ("UptimeRobot", "UptimeRobot"),
            ("Pingdom", "Pingdom"),
            ("StatusCake", "StatusCake"),
            ("Site24x7", "Site24x7"),
            ("Uptime-Kuma", "Uptime-Kuma"),
            ("Better Uptime Bot", "Better Uptime Bot"),
            ("NewRelicPinger", "NewRelicPinger"),

            // HTTP clients and libraries
            ("curl/", "curl"),
            ("Wget/", "Wget"),
            ("python-requests/", "python-requests"),
            ("Python-urllib/", "Python-urllib"),
            ("python-httpx/", "python-httpx"),
            ("aiohttp/", "aiohttp"),
            ("Go-http-client/", "Go-http-client"),
            ("okhttp/", "okhttp"),
            ("Java/", "Java"),
            ("Java-http-client/", "Java"),
            ("Apache-HttpClient/", "Apache-HttpClient"),
            ("axios/", "axios"),
            ("node-fetch/", "node-fetch"),
            ("libwww-perl/", "libwww-perl"),
            ("GuzzleHttp/", "GuzzleHttp"),
            ("Scrapy/", "Scrapy"),
            ("PostmanRuntime/", "PostmanRuntime"),
            ("Dart/", "Dart"),

            // Headless and automated browsers
            ("HeadlessChrome", "HeadlessChrome"),
            ("PhantomJS", "PhantomJS"),
            ("Chrome-Lighthouse", "Chrome-Lighthouse"),
        ];

        private static readonly SearchValues<string> BotTokens = SearchValues.Create(Tokens(KnownBots), StringComparison.OrdinalIgnoreCase);

        // KnownBots bucketed by the lower-cased first letter, longest token first, to name a hit quickly.
        private static readonly (string Token, string Name)[][] BotsByFirstLetter = Bucket(KnownBots);

        private static readonly SearchValues<string> BotWords =
            SearchValues.Create(["bot", "crawler", "spider", "scraper"], StringComparison.OrdinalIgnoreCase);

        private static string? FindKnownBot(ReadOnlySpan<char> ua)
        {
            var offset = 0;
            while (offset < ua.Length)
            {
                var found = ua[offset..].IndexOfAny(BotTokens);
                if (found < 0)
                    return null;

                var at = offset + found;
                if (at == 0 || !char.IsAsciiLetterOrDigit(ua[at - 1]))
                {
                    var tail = ua[at..];
                    foreach (var (token, name) in BotsByFirstLetter[ua[at] | 0x20])
                    {
                        if (tail.StartsWith(token, StringComparison.OrdinalIgnoreCase))
                            return name;
                    }
                }

                offset = at + 1;
            }

            return null;
        }

        /// <summary>
        /// The generic rule: a product token containing bot, crawler, spider or scraper names itself. The
        /// token (letters, digits, <c>-</c>, <c>_</c>, <c>.</c>) must start a word and be a product token: it
        /// carries a version (<c>MojeekBot/0.11</c>), stands outside any comment, or is an item of a
        /// <c>(compatible; …)</c> comment (<c>(compatible; SeekportBot; …)</c>). So a device model in the
        /// platform comment (<c>(Linux; Android 10; CUBOT X30)</c>) and a URL
        /// (<c>+http://example.com/bot.html</c>) do not count. Allocates the returned name.
        /// </summary>
        private static string? FindSelfDeclaredBot(ReadOnlySpan<char> ua)
        {
            var offset = 0;
            while (offset < ua.Length)
            {
                var found = ua[offset..].IndexOfAny(BotWords);
                if (found < 0)
                    return null;

                var start = offset + found;
                while (start > 0 && IsTokenChar(ua[start - 1]))
                    start--;

                var end = offset + found;
                while (end < ua.Length && IsTokenChar(ua[end]))
                    end++;

                if (IsProductToken(ua, start, end))
                    return new string(ua[start..end]);

                offset = end;
            }

            return null;
        }

        private static bool IsProductToken(ReadOnlySpan<char> ua, int start, int end)
        {
            if (start > 0 && ua[start - 1] is not (' ' or '(' or ';' or ',' or '['))
                return false;

            if (end < ua.Length && ua[end] == '/')
                return true;

            var before = ua[..start];
            var open = before.LastIndexOf('(');
            if (open <= before.LastIndexOf(')'))
                return true;

            // Inside a comment: only a whole item of a bot-style "(compatible; …)" comment.
            return ua[(open + 1)..].StartsWith("compatible", StringComparison.OrdinalIgnoreCase)
                && (end == ua.Length || ua[end] is ';' or ')');
        }

        private static bool IsTokenChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.';

        private static string[] Tokens((string Token, string Name)[] table)
        {
            var tokens = new string[table.Length];
            for (var i = 0; i < table.Length; i++)
                tokens[i] = table[i].Token;

            return tokens;
        }

        private static (string Token, string Name)[][] Bucket((string Token, string Name)[] table)
        {
            var buckets = new List<(string Token, string Name)>[128];
            foreach (var entry in table)
            {
                var first = entry.Token[0] | 0x20;
                (buckets[first] ??= []).Add(entry);
            }

            var result = new (string Token, string Name)[128][];
            for (var i = 0; i < result.Length; i++)
            {
                var bucket = buckets[i];
                if (bucket is null)
                {
                    result[i] = [];
                    continue;
                }

                bucket.Sort(static (a, b) => b.Token.Length.CompareTo(a.Token.Length));
                result[i] = [.. bucket];
            }

            return result;
        }
    }
}
