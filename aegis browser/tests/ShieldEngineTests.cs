using System;
using System.IO;
using AegisBrowser;

internal static class ShieldEngineTests
{
    private static int _failures;

    private static void AssertBlocked(ShieldEngine engine, string request, string page)
    {
        string reason;
        if (!engine.ShouldBlockRequest(request, page, out reason))
        {
            Console.Error.WriteLine("EXPECTED BLOCK: " + request);
            _failures++;
        }
    }

    private static void AssertAllowed(ShieldEngine engine, string request, string page)
    {
        string reason;
        if (engine.ShouldBlockRequest(request, page, out reason))
        {
            Console.Error.WriteLine("EXPECTED ALLOW: " + request + " (" + reason + ")");
            _failures++;
        }
    }

    public static int Main()
    {
        string list = Path.GetTempFileName();
        try
        {
            File.WriteAllText(list,
                "||ads.example^\n" +
                "||tracker.example^$third-party\n" +
                "||cdn.example^/track.js\n" +
                "0.0.0.0 telemetry.example\n" +
                "127.0.0.1 pixel.example # tracker\n");
            ShieldEngine engine = new ShieldEngine(list, null, new BrowserSettings());

            AssertBlocked(engine, "https://cdn.ads.example/banner.js", "https://news.example/");
            // $third-party rule must block third-party requests, allow first-party requests
            AssertBlocked(engine, "https://tracker.example/collect", "https://news.example/");
            AssertAllowed(engine, "https://tracker.example/app.js", "https://tracker.example/");
            AssertBlocked(engine, "https://telemetry.example/events", "https://news.example/");
            AssertBlocked(engine, "https://pixel.example/p.gif", "https://news.example/");
            AssertBlocked(engine, "https://cdn.example/track.js", "https://news.example/");
            AssertBlocked(engine, "https://sub.cdn.example/track.js", "https://news.example/");
            AssertBlocked(engine, "https://ad-host.example/pagead/request", "https://news.example/");
            AssertBlocked(engine, "https://metrics.vendor.example/collect?event=view", "https://news.example/");
            AssertBlocked(engine, "https://metrics.vendor.example/pixel?id=1", "https://news.example/");
            AssertBlocked(engine, "https://telemetry.thirdparty.example/data", "https://news.example/");
            AssertAllowed(engine, "https://static.example/app.js", "https://news.example/");
            AssertAllowed(engine, "https://cdn.example/library.js", "https://news.example/");

            // Aggressive mode blocks additional RTB/ad paths for third-party
            BrowserSettings aggrSettings = new BrowserSettings { AggressiveAdBlock = true };
            ShieldEngine aggr = new ShieldEngine(list, null, aggrSettings);
            AssertBlocked(aggr, "https://vendor.example/rtb/bid?x=1", "https://news.example/");
            AssertAllowed(engine, "https://vendor.example/rtb/bid?x=1", "https://news.example/");

            // Tracking parameter stripping
            int stripped;
            string cleaned = engine.StripTrackingParameters(
                "https://shop.example/item?id=42&utm_source=ig&fbclid=abc&gad_source=1&srsltid=xyz&color=red",
                out stripped);
            if (stripped != 4 || cleaned != "https://shop.example/item?id=42&color=red")
            {
                Console.Error.WriteLine("UNEXPECTED STRIP RESULT: count=" + stripped + " url=" + cleaned);
                _failures++;
            }

            // Verify RuleCount includes domain, third-party, and path rules
            if (engine.RuleCount != 5)
            {
                Console.Error.WriteLine("UNEXPECTED RULE COUNT: " + engine.RuleCount);
                _failures++;
            }

            // Verify generated script fixes (hasAdKeys defined, no naive Sponsored text wipe, optional dark mode)
            string scriptDefault = ShieldEngine.BuildPrivacyInjectionScript(true, true, true, true, false);
            if (!scriptDefault.Contains("const hasAdKeys =")) { Console.Error.WriteLine("MISSING hasAdKeys"); _failures++; }
            if (scriptDefault.Contains("__aegis_dark")) { Console.Error.WriteLine("DARK MODE SHOULD BE OFF BY DEFAULT"); _failures++; }
            if (scriptDefault.Contains("text.indexOf('Sponsored')")) { Console.Error.WriteLine("NAIVE SPONSORED REMOVAL STILL PRESENT"); _failures++; }

            string scriptDark = ShieldEngine.BuildPrivacyInjectionScript(true, true, false, false, true);
            if (!scriptDark.Contains("__aegis_dark")) { Console.Error.WriteLine("DARK MODE SHOULD BE ON WHEN ENABLED"); _failures++; }
            if (scriptDark.Contains("adSlots")) { Console.Error.WriteLine("YT ADBLOCK SHOULD BE OFF WHEN DISABLED"); _failures++; }
            if (scriptDark.Contains("#onetrust-consent-sdk")) { Console.Error.WriteLine("COOKIE BANNERS SHOULD BE OFF WHEN DISABLED"); _failures++; }

            ShieldEngine bundled = new ShieldEngine("data/blocklist.txt", null, new BrowserSettings());
            AssertBlocked(bundled, "https://securepubads.g.doubleclick.net/tag/js/gpt.js", "https://news.example/");
            AssertBlocked(bundled, "https://cdn.taboola.com/libtrc/unip.js", "https://news.example/");
            AssertBlocked(bundled, "https://www.youtube.com/api/stats/ads?ver=2", "https://www.youtube.com/watch?v=x");
            AssertBlocked(bundled, "https://www.youtube.com/api/stats/watchtime?ver=2", "https://www.youtube.com/watch?v=x");
            AssertAllowed(bundled, "https://www.example.com/content.js", "https://www.example.com/");

            return _failures == 0 ? 0 : 1;
        }
        finally { File.Delete(list); }
    }
}
