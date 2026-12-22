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
            AssertBlocked(engine, "https://tracker.example/collect", "https://news.example/");
            AssertBlocked(engine, "https://telemetry.example/events", "https://news.example/");
            AssertBlocked(engine, "https://pixel.example/p.gif", "https://news.example/");
            AssertBlocked(engine, "https://cdn.example/track.js", "https://news.example/");
            AssertBlocked(engine, "https://ad-host.example/pagead/request", "https://news.example/");
            AssertBlocked(engine, "https://metrics.vendor.example/collect?event=view", "https://news.example/");
            AssertBlocked(engine, "https://metrics.vendor.example/pixel?id=1", "https://news.example/");
            AssertAllowed(engine, "https://static.example/app.js", "https://news.example/");
            AssertAllowed(engine, "https://cdn.example/library.js", "https://news.example/");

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
