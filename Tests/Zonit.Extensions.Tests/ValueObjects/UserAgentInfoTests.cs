using static Zonit.Extensions.UserAgentDevice;
using static Zonit.Extensions.UserAgentOs;

namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// <see cref="UserAgent.GetInfo"/> against real user-agent strings. Each case goes through
/// <see cref="UserAgent.FromHeader"/> first, as a request header would.
/// </summary>
public class UserAgentInfoTests
{
    public sealed record Expected(
        UserAgentDevice Device,
        UserAgentOs Os,
        string Browser = "",
        int? Version = null,
        string? App = null,
        string? Bot = null,
        bool WebView = false);

    private static readonly List<(string Label, string Header, Expected Expected)> Cases =
    [
        // ----- Desktop browsers -----
        ("Chrome / Windows", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            new(Desktop, UserAgentOs.Windows, "Chrome", 131)),
        ("Chrome / macOS", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            new(Desktop, MacOS, "Chrome", 131)),
        ("Chrome / Linux", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            new(Desktop, Linux, "Chrome", 131)),
        ("Chrome / ChromeOS", "Mozilla/5.0 (X11; CrOS x86_64 14541.0.0) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            new(Desktop, ChromeOS, "Chrome", 131)),
        ("Edge / Windows", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0",
            new(Desktop, UserAgentOs.Windows, "Edge", 131)),
        ("Edge / macOS", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0",
            new(Desktop, MacOS, "Edge", 131)),
        ("Edge legacy (EdgeHTML)", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/70.0.3538.102 Safari/537.36 Edge/18.19582",
            new(Desktop, UserAgentOs.Windows, "Edge", 18)),
        ("Firefox / Windows", "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0",
            new(Desktop, UserAgentOs.Windows, "Firefox", 133)),
        ("Firefox / macOS", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10.15; rv:133.0) Gecko/20100101 Firefox/133.0",
            new(Desktop, MacOS, "Firefox", 133)),
        ("Firefox / Ubuntu", "Mozilla/5.0 (X11; Ubuntu; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0",
            new(Desktop, Linux, "Firefox", 133)),
        ("Safari / macOS", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Safari/605.1.15",
            new(Desktop, MacOS, "Safari", 18)),
        ("Opera / Windows", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36 OPR/115.0.0.0",
            new(Desktop, UserAgentOs.Windows, "Opera", 115)),
        ("Yandex Browser / Windows", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/128.0.0.0 YaBrowser/24.10.0.0 Safari/537.36",
            new(Desktop, UserAgentOs.Windows, "Yandex Browser", 24)),
        ("Samsung Internet / DeX", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/26.0 Chrome/122.0.0.0 Safari/537.36",
            new(Desktop, Linux, "Samsung Internet", 26)),
        ("Internet Explorer 11", "Mozilla/5.0 (Windows NT 10.0; WOW64; Trident/7.0; rv:11.0) like Gecko",
            new(Desktop, UserAgentOs.Windows, "Internet Explorer", 11)),
        ("Internet Explorer 10", "Mozilla/5.0 (compatible; MSIE 10.0; Windows NT 6.1; Trident/6.0)",
            new(Desktop, UserAgentOs.Windows, "Internet Explorer", 10)),

        // ----- Mobile and tablet browsers -----
        ("Chrome / Android phone", "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36",
            new(Mobile, Android, "Chrome", 131)),
        ("Chrome / Android tablet", "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            new(Tablet, Android, "Chrome", 131)),
        ("Chrome / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_7 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/131.0.6778.73 Mobile/15E148 Safari/604.1",
            new(Mobile, IOS, "Chrome", 131)),
        ("Chrome / iPad", "Mozilla/5.0 (iPad; CPU OS 17_7 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/131.0.6778.73 Mobile/15E148 Safari/604.1",
            new(Tablet, IOS, "Chrome", 131)),
        ("Edge / Android", "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36 EdgA/131.0.0.0",
            new(Mobile, Android, "Edge", 131)),
        ("Edge / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_7 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 EdgiOS/131.0.2903.68 Mobile/15E148 Safari/605.1.15",
            new(Mobile, IOS, "Edge", 131)),
        ("Firefox / Android phone", "Mozilla/5.0 (Android 14; Mobile; rv:133.0) Gecko/133.0 Firefox/133.0",
            new(Mobile, Android, "Firefox", 133)),
        ("Firefox / Android tablet", "Mozilla/5.0 (Android 14; Tablet; rv:133.0) Gecko/133.0 Firefox/133.0",
            new(Tablet, Android, "Firefox", 133)),
        ("Firefox / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_7 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) FxiOS/133.0 Mobile/15E148 Safari/605.1.15",
            new(Mobile, IOS, "Firefox", 133)),
        ("Safari / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1",
            new(Mobile, IOS, "Safari", 18)),
        ("Safari / iPad, mobile mode", "Mozilla/5.0 (iPad; CPU OS 17_7 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.7 Mobile/15E148 Safari/604.1",
            new(Tablet, IOS, "Safari", 17)),
        ("Safari / iPad, desktop mode (reads as macOS)", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.7 Safari/605.1.15",
            new(Desktop, MacOS, "Safari", 17)),
        ("Opera / Android", "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36 OPR/86.0.0.0",
            new(Mobile, Android, "Opera", 86)),
        ("Opera Mini (Presto)", "Opera/9.80 (Android; Opera Mini/36.2.2254/119.132; U; id) Presto/2.12.423 Version/12.16",
            new(UserAgentDevice.Unknown, Android, "Opera Mini", 36)),
        ("Samsung Internet / phone", "Mozilla/5.0 (Linux; Android 14; SAMSUNG SM-S918B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/26.0 Chrome/122.0.0.0 Mobile Safari/537.36",
            new(Mobile, Android, "Samsung Internet", 26)),
        ("Samsung Internet / tablet", "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/26.0 Chrome/122.0.0.0 Safari/537.36",
            new(Tablet, Android, "Samsung Internet", 26)),
        ("UC Browser / Android", "Mozilla/5.0 (Linux; U; Android 10; en-US; RMX2185 Build/QP1A.190711.020) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/78.0.3904.108 UCBrowser/13.4.0.1306 Mobile Safari/537.36",
            new(Mobile, Android, "UC Browser", 13)),

        // ----- In-app browsers -----
        ("Facebook / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_1_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 [FBAN/FBIOS;FBAV/441.0.0.23.105;FBBV/534016539;FBDV/iPhone15,3;FBMD/iPhone;FBSN/iOS;FBSV/17.1.1;FBSS/3;FBID/phone;FBLC/en_US;FBOP/5;FBRV/535587034]",
            new(Mobile, IOS, App: "Facebook", WebView: true)),
        ("Facebook / Android", "Mozilla/5.0 (Linux; Android 14; Pixel 8 Build/UQ1A.240105.004; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/120.0.6099.193 Mobile Safari/537.36 [FB_IAB/FB4A;FBAV/445.0.0.34.118;]",
            new(Mobile, Android, "Chrome", 120, App: "Facebook", WebView: true)),
        ("Messenger / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 16_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 [FBAN/MessengerForiOS;FBAV/428.0.0.36.111;FBBV/522187263;FBDV/iPhone13,2;FBMD/iPhone;FBSN/iOS;FBSV/16.6;FBSS/3;FBID/phone;FBLC/en_US;FBOP/5]",
            new(Mobile, IOS, App: "Messenger", WebView: true)),
        ("Instagram / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 Instagram 312.0.0.22.114 (iPhone14,5; iOS 17_1; en_US; en-US; scale=3.00; 1170x2532; 541635890)",
            new(Mobile, IOS, App: "Instagram", WebView: true)),
        ("Instagram / Android", "Mozilla/5.0 (Linux; Android 13; SM-G991B Build/TP1A.220624.014; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/119.0.6045.163 Mobile Safari/537.36 Instagram 309.1.0.41.113 Android (33/13; 480dpi; 1080x2176; samsung; SM-G991B; o1s; exynos2100; en_US; 541635863)",
            new(Mobile, Android, "Chrome", 119, App: "Instagram", WebView: true)),
        ("TikTok / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_1_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 musical_ly_32.5.0 JsSdk/2.0 NetType/WIFI Channel/App Store ByteLocale/en Region/US ByteFullLocale/en isDarkMode/0 WKWebView/1 RevealType/Dialog BytedanceWebview/d8a21c6",
            new(Mobile, IOS, App: "TikTok", WebView: true)),
        ("TikTok / Android", "Mozilla/5.0 (Linux; Android 13; SM-A536B Build/TP1A.220624.014; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/119.0.6045.193 Mobile Safari/537.36 trill_320405 JsSdk/1.0 NetType/WIFI Channel/googleplay AppName/musical_ly app_version/32.4.5 ByteLocale/en ByteFullLocale/en Region/PL Spark/1.4.6.3-bugfix AppVersion/32.4.5 BytedanceWebview/d8a21c6",
            new(Mobile, Android, "Chrome", 119, App: "TikTok", WebView: true)),
        ("LinkedIn / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 [LinkedInApp]/9.29.6730",
            new(Mobile, IOS, App: "LinkedIn", WebView: true)),
        ("LinkedIn / Android", "Mozilla/5.0 (Linux; Android 14; SM-S911B Build/UP1A.231005.007; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/120.0.6099.144 Mobile Safari/537.36 [LinkedInApp]/4.1.896",
            new(Mobile, Android, "Chrome", 120, App: "LinkedIn", WebView: true)),
        ("Snapchat / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0_3 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 Snapchat/12.58.0.33 (like Safari/8616.2.9.10.4, panda)",
            new(Mobile, IOS, App: "Snapchat", WebView: true)),
        ("Pinterest / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 16_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 [Pinterest/iOS]",
            new(Mobile, IOS, App: "Pinterest", WebView: true)),
        ("WeChat / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 MicroMessenger/8.0.44(0x18002c2f) NetType/WIFI Language/zh_CN",
            new(Mobile, IOS, App: "WeChat", WebView: true)),
        ("LINE / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 16_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 Safari Line/13.10.0",
            new(Mobile, IOS, App: "LINE", WebView: true)),
        ("Google app / iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) GSA/291.0.586380720 Mobile/15E148 Safari/604.1",
            new(Mobile, IOS, App: "Google", WebView: true)),

        // ----- WebViews without a named app -----
        ("Android WebView", "Mozilla/5.0 (Linux; Android 14; SM-S918B Build/UP1A.231005.007; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/119.0.6045.163 Mobile Safari/537.36",
            new(Mobile, Android, "Chrome", 119, WebView: true)),
        ("Android WebView, pre-Lollipop", "Mozilla/5.0 (Linux; Android 4.4.2; Nexus 5 Build/KOT49H) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/30.0.0.0 Mobile Safari/537.36",
            new(Mobile, Android, "Chrome", 30, WebView: true)),
        ("iOS WKWebView", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148",
            new(Mobile, IOS, WebView: true)),

        // ----- Search engines -----
        ("Googlebot", "Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Googlebot")),
        ("Googlebot smartphone", "Mozilla/5.0 (Linux; Android 6.0.1; Nexus 5X Build/MMB29P) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.6778.69 Mobile Safari/537.36 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)",
            new(Mobile, Android, "Chrome", 131, Bot: "Googlebot")),
        ("bingbot", "Mozilla/5.0 (compatible; bingbot/2.0; +http://www.bing.com/bingbot.htm)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "bingbot")),
        ("Applebot", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_5) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/13.1.1 Safari/605.1.15 (Applebot/0.1; +http://www.apple.com/go/applebot)",
            new(Desktop, MacOS, "Safari", 13, Bot: "Applebot")),
        ("DuckDuckBot", "DuckDuckBot/1.1; (+http://duckduckgo.com/duckduckbot.html)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "DuckDuckBot")),
        ("YandexBot", "Mozilla/5.0 (compatible; YandexBot/3.0; +http://yandex.com/bots)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "YandexBot")),
        ("Baiduspider", "Mozilla/5.0 (compatible; Baiduspider/2.0; +http://www.baidu.com/search/spider.html)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Baiduspider")),
        ("Yahoo Slurp", "Mozilla/5.0 (compatible; Yahoo! Slurp; http://help.yahoo.com/help/us/ysearch/slurp)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Slurp")),

        // ----- AI crawlers -----
        ("GPTBot", "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko); compatible; GPTBot/1.2; +https://openai.com/gptbot",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "GPTBot")),
        ("ChatGPT-User", "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko); compatible; ChatGPT-User/1.0; +https://openai.com/bot",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "ChatGPT-User")),
        ("ClaudeBot", "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; ClaudeBot/1.0; +claudebot@anthropic.com)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "ClaudeBot")),
        ("PerplexityBot", "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; PerplexityBot/1.0; +https://perplexity.ai/perplexitybot)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "PerplexityBot")),
        ("CCBot", "CCBot/2.0 (https://commoncrawl.org/faq/)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "CCBot")),
        ("Bytespider", "Mozilla/5.0 (Linux; Android 5.0) AppleWebKit/537.36 (KHTML, like Gecko) Mobile Safari/537.36 (compatible; Bytespider; spider-feedback@bytedance.com)",
            new(Mobile, Android, Bot: "Bytespider")),
        ("Amazonbot", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_10_1) AppleWebKit/600.2.5 (KHTML, like Gecko) Version/8.0.2 Safari/600.2.5 (Amazonbot/0.1; +https://developer.amazon.com/support/amazonbot)",
            new(Desktop, MacOS, "Safari", 8, Bot: "Amazonbot")),
        ("meta-externalagent", "meta-externalagent/1.1 (+https://developers.facebook.com/docs/sharing/webmasters/crawler)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "meta-externalagent")),

        // ----- Link-preview bots -----
        ("facebookexternalhit", "facebookexternalhit/1.1 (+http://www.facebook.com/externalhit_uatext.php)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "facebookexternalhit")),
        ("Twitterbot", "Twitterbot/1.0",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Twitterbot")),
        ("LinkedInBot", "LinkedInBot/1.0 (compatible; Mozilla/5.0; Apache-HttpClient +http://www.linkedin.com)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "LinkedInBot")),
        ("Slackbot", "Slackbot-LinkExpanding 1.0 (+https://api.slack.com/robots)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Slackbot")),
        ("WhatsApp", "WhatsApp/2.23.20.0 A",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "WhatsApp")),
        ("TelegramBot (first by position, not TwitterBot)", "TelegramBot (like TwitterBot)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "TelegramBot")),
        ("Discordbot", "Mozilla/5.0 (compatible; Discordbot/2.0; +https://discordapp.com)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Discordbot")),

        // ----- SEO crawlers -----
        ("AhrefsBot", "Mozilla/5.0 (compatible; AhrefsBot/7.0; +http://ahrefs.com/robot/)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "AhrefsBot")),
        ("SemrushBot", "Mozilla/5.0 (compatible; SemrushBot/7~bl; +http://www.semrush.com/bot.html)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "SemrushBot")),
        ("MJ12bot", "Mozilla/5.0 (compatible; MJ12bot/v1.4.8; http://mj12bot.com/)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "MJ12bot")),
        ("DotBot", "Mozilla/5.0 (compatible; DotBot/1.2; +https://opensiteexplorer.org/dotbot; help@moz.com)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "DotBot")),

        // ----- Uptime monitors -----
        ("UptimeRobot", "Mozilla/5.0+(compatible; UptimeRobot/2.0; http://www.uptimerobot.com/)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "UptimeRobot")),
        ("Pingdom", "Pingdom.com_bot_version_1.4_(http://www.pingdom.com/)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Pingdom")),

        // ----- HTTP clients -----
        ("curl", "curl/8.4.0", new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "curl")),
        ("Wget", "Wget/1.21.4", new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Wget")),
        ("python-requests", "python-requests/2.31.0", new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "python-requests")),
        ("Go-http-client", "Go-http-client/2.0", new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Go-http-client")),
        ("okhttp", "okhttp/4.12.0", new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "okhttp")),
        ("Java", "Java/17.0.9", new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "Java")),
        ("axios", "axios/1.6.2", new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "axios")),
        ("node-fetch", "node-fetch/1.0 (+https://github.com/bitinn/node-fetch)", new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "node-fetch")),

        // ----- Headless browsers -----
        ("HeadlessChrome", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/131.0.0.0 Safari/537.36",
            new(Desktop, Linux, "Chrome", 131, Bot: "HeadlessChrome")),

        // ----- Unknown bots: the generic rule -----
        ("generic: versioned token in a comment", "Mozilla/5.0 (compatible; MojeekBot/0.11; +https://www.mojeek.com/bot.html)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "MojeekBot")),
        ("generic: hyphenated token", "Mozilla/5.0 (compatible; coccocbot-web/1.0; +http://help.coccoc.com/searchengine)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "coccocbot-web")),
        ("generic: bare item of a compatible comment", "Mozilla/5.0 (compatible; SeekportBot; +https://bot.seekport.com)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown, Bot: "SeekportBot")),

        // ----- Not bots, although the text contains a bot word -----
        ("device model containing 'bot'", "Mozilla/5.0 (Linux; Android 10; CUBOT X30) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36",
            new(Mobile, Android, "Chrome", 131)),
        ("URL containing 'bot'", "Mozilla/5.0 (compatible; +http://example.com/bot.html)",
            new(UserAgentDevice.Unknown, UserAgentOs.Unknown)),

        // ----- Junk -----
        ("garbage", "!!!", new(UserAgentDevice.Unknown, UserAgentOs.Unknown)),
        ("Mozilla alone", "Mozilla/5.0", new(UserAgentDevice.Unknown, UserAgentOs.Unknown)),
        ("unbalanced parenthesis", "Mozilla/5.0 (Windows NT 10.0; Win64", new(Desktop, UserAgentOs.Windows)),
        ("unbalanced bracket", "Mozilla/5.0 (iPhone) AppleWebKit/605.1.15 [FBAN/FBIOS", new(Mobile, IOS, App: "Facebook", WebView: true)),
        ("absurd version", "Mozilla/5.0 (Windows NT 10.0) Chrome/99999999999999.0", new(Desktop, UserAgentOs.Windows, "Chrome")),
        ("control characters (header injection)", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)\r\nX-Injected: 1 AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            new(Desktop, UserAgentOs.Windows, "Chrome", 131)),
        ("non-ASCII device model", "Mozilla/5.0 (Linux; Android 14; Pixel 8 Pro – ドコモ) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36",
            new(Mobile, Android, "Chrome", 131)),
        ("overlong, cut at 512", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 " + new string('x', 2000),
            new(Desktop, UserAgentOs.Windows, "Chrome", 131)),
    ];

    public static TheoryData<string> Labels()
    {
        var data = new TheoryData<string>();
        foreach (var (label, _, _) in Cases)
            data.Add(label);

        return data;
    }

    [Theory]
    [MemberData(nameof(Labels))]
    public void Corpus(string label)
    {
        var (_, header, expected) = Cases.Single(c => c.Label == label);

        var ua = UserAgent.FromHeader(header);
        var info = ua.GetInfo();

        Assert.True(ua.HasValue);
        Assert.Equal(expected, new Expected(info.Device, info.Os, info.Browser, info.BrowserVersion, info.App, info.Bot, info.IsWebView));
        Assert.Equal(expected.Bot is not null, info.IsBot);
    }

    [Fact]
    public void Corpus_labels_are_unique()
        => Assert.Equal(Cases.Count, Cases.Select(c => c.Label).Distinct().Count());

    [Fact]
    public void Empty_reads_as_nothing()
    {
        var info = UserAgent.Empty.GetInfo();

        Assert.Equal(default, info);
        Assert.Equal(string.Empty, info.Browser);
        Assert.False(info.IsBot);   // an absent header declares nothing; check HasValue if that matters to you
    }

    [Fact]
    public void Known_names_are_the_same_instances_on_every_call()
    {
        var a = UserAgent.FromHeader("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)").GetInfo();
        var b = UserAgent.FromHeader("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)").GetInfo();

        Assert.Same(a.Bot, b.Bot);
        Assert.Same(string.IsInterned(a.Bot!), a.Bot);
    }

    [Fact]
    public void GetInfo_does_not_allocate_for_known_user_agents()
    {
        // Every case except the generic-rule bots, whose names are cut out of the header.
        var agents = Cases
            .Where(c => !c.Label.StartsWith("generic:", StringComparison.Ordinal))
            .Select(c => UserAgent.FromHeader(c.Header))
            .ToArray();

        foreach (var agent in agents)
            agent.GetInfo();   // warm-up: static tables, JIT

        // Tiered compilation promotes hot methods while the loop runs, and that bookkeeping can
        // allocate on this thread depending on how busy the rest of the test run is. Code that
        // allocates does so on every attempt; take the best of a few.
        var allocated = long.MaxValue;
        for (var attempt = 0; attempt < 5 && allocated != 0; attempt++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var round = 0; round < 50; round++)
            {
                foreach (var agent in agents)
                    agent.GetInfo();
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Only_a_generic_bot_name_allocates()
    {
        var agent = UserAgent.FromHeader("Mozilla/5.0 (compatible; MojeekBot/0.11; +https://www.mojeek.com/bot.html)");

        Assert.NotSame(agent.GetInfo().Bot, agent.GetInfo().Bot);
        Assert.Equal(agent.GetInfo().Bot, agent.GetInfo().Bot);
    }
}
