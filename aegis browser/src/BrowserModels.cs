using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AegisBrowser
{
    public class BrowserSettings
    {
        public string SearchEngine { get; set; }
        public bool ShieldsEnabled { get; set; }
        public bool HttpsUpgrade { get; set; }
        public bool AntiFingerprint { get; set; }
        public bool CosmeticFiltering { get; set; }
        public bool BlockCookieBanners { get; set; }
        public bool BlockYouTubeAds { get; set; }
        public bool BlockTrackerHeuristics { get; set; }
        public bool SendGpcDntHeaders { get; set; }
        public bool AggressiveAdBlock { get; set; }
        public bool AutoDarkMode { get; set; }
        public bool StripTrackingParams { get; set; }
        public bool StripCrossOriginReferer { get; set; }
        public bool BlockPopups { get; set; }
        public bool BlockDangerousDownloads { get; set; }
        public bool PhishingWarning { get; set; }
        public bool AutoSleepTabs { get; set; }
        public int AutoSleepMinutes { get; set; }
        public bool AggressiveLowRamMode { get; set; }
        public bool SleepNewTabs { get; set; }
        public bool RestoreSessionOnStartup { get; set; }
        public bool ClearDataOnExit { get; set; }
        public bool AutoUpdateFilters { get; set; }
        public string LastFilterUpdateUtc { get; set; }
        public bool ShowBookmarksBar { get; set; }
        public bool ShowStatusBar { get; set; }
        public string HomePageUrl { get; set; }
        public string ThemePreset { get; set; }
        public string AccentColorHex { get; set; }
        public string WallpaperFileName { get; set; }
        public int WallpaperDimPercent { get; set; }
        public bool ShowNewTabClock { get; set; }
        public bool ShowNewTabStats { get; set; }
        public bool ShowNewTabShortcuts { get; set; }
        public List<BookmarkItem> NewTabShortcuts { get; set; }
        public List<string> WhitelistedHosts { get; set; }
        public List<string> CustomBlockedDomains { get; set; }
        public Dictionary<string, string> SitePermissions { get; set; }

        public BrowserSettings()
        {
            SearchEngine = "Brave";
            ShieldsEnabled = true;
            HttpsUpgrade = true;
            AntiFingerprint = true;
            CosmeticFiltering = true;
            BlockCookieBanners = true;
            BlockYouTubeAds = true;
            BlockTrackerHeuristics = true;
            SendGpcDntHeaders = true;
            AggressiveAdBlock = false;
            AutoDarkMode = false; // Default OFF to avoid breaking sites with invert filter
            StripTrackingParams = true;
            StripCrossOriginReferer = true;
            BlockPopups = true;
            BlockDangerousDownloads = true;
            PhishingWarning = true;
            AutoSleepTabs = true;
            AutoSleepMinutes = 2;
            AggressiveLowRamMode = false; // Default OFF for stronger Site Isolation
            SleepNewTabs = true;
            RestoreSessionOnStartup = false;
            ClearDataOnExit = false;
            AutoUpdateFilters = true;
            LastFilterUpdateUtc = "";
            ShowBookmarksBar = true;
            ShowStatusBar = true;
            HomePageUrl = "aegis://newtab";
            ThemePreset = "Midnight";
            AccentColorHex = "#FB542B";
            WallpaperFileName = "";
            WallpaperDimPercent = 35;
            ShowNewTabClock = true;
            ShowNewTabStats = true;
            ShowNewTabShortcuts = true;
            NewTabShortcuts = new List<BookmarkItem>();
            WhitelistedHosts = new List<string>();
            CustomBlockedDomains = new List<string>();
            SitePermissions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public string GetSearchTemplate()
        {
            switch ((SearchEngine ?? "Brave").ToLowerInvariant())
            {
                case "duckduckgo": return "https://duckduckgo.com/?q={q}";
                case "startpage": return "https://www.startpage.com/sp/search?query={q}";
                case "qwant": return "https://www.qwant.com/?q={q}";
                case "google": return "https://www.google.com/search?q={q}";
                default: return "https://search.brave.com/search?q={q}";
            }
        }

        public string GetSearchEngineDisplayName()
        {
            switch ((SearchEngine ?? "Brave").ToLowerInvariant())
            {
                case "duckduckgo": return "DuckDuckGo";
                case "startpage": return "Startpage";
                case "qwant": return "Qwant";
                case "google": return "Google";
                default: return "Brave Search";
            }
        }
    }

    public class BookmarkItem
    {
        public string Title { get; set; }
        public string Url { get; set; }
    }

    public class HistoryItem
    {
        public string Title { get; set; }
        public string Url { get; set; }
        public string TimestampUtc { get; set; }
    }

    public class DownloadEntry
    {
        public string FileName { get; set; }
        public string FilePath { get; set; }
        public string Url { get; set; }
        public string Status { get; set; }
        public long BytesReceived { get; set; }
        public long TotalBytes { get; set; }
        public string TimestampUtc { get; set; }
    }

    public class ShieldStats
    {
        public long TotalBlocked { get; set; }
        public long TotalParamsStripped { get; set; }
        public long TotalHttpsUpgrades { get; set; }
        public long TotalReferersHardened { get; set; }
        public long TotalTabsSlept { get; set; }

        public string FormatBytesSaved()
        {
            double kb = TotalBlocked * 52.0;
            if (kb < 1024) return Math.Round(kb).ToString("0") + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.0") + " MB";
            return (mb / 1024.0).ToString("0.00") + " GB";
        }
    }

    public class DataStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AegisBrowser-DPAPI-v2");
        private readonly string _dir;
        private readonly JavaScriptSerializer _json;

        public BrowserSettings Settings { get; private set; }
        public List<BookmarkItem> Bookmarks { get; private set; }
        public List<HistoryItem> History { get; private set; }
        public List<string> SavedSessionUrls { get; private set; }
        public ShieldStats Stats { get; private set; }

        public string DataDirectory { get { return _dir; } }
        public string RemoteBlocklistPath { get { return Path.Combine(_dir, "remote_blocklist.txt"); } }

        public DataStore()
        {
            _dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AegisBrowser");
            Directory.CreateDirectory(_dir);
            _json = new JavaScriptSerializer { MaxJsonLength = 12 * 1024 * 1024 };
            LoadAll();
        }

        private string FilePath(string name)
        {
            return Path.Combine(_dir, name);
        }

        private T LoadPlain<T>(string name, Func<T> fallback) where T : class
        {
            try
            {
                string path = FilePath(name);
                if (File.Exists(path))
                {
                    T obj = _json.Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
                    if (obj != null) return obj;
                }
            }
            catch { }
            return fallback();
        }

        private void SavePlain<T>(string name, T obj)
        {
            try
            {
                File.WriteAllText(FilePath(name), _json.Serialize(obj), Encoding.UTF8);
            }
            catch { }
        }

        // DPAPI-encrypted storage tied to the current Windows user account
        private T LoadEncrypted<T>(string name, Func<T> fallback) where T : class
        {
            try
            {
                string path = FilePath(name);
                if (File.Exists(path))
                {
                    byte[] encrypted = File.ReadAllBytes(path);
                    byte[] decrypted = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                    string raw = Encoding.UTF8.GetString(decrypted);
                    T obj = _json.Deserialize<T>(raw);
                    if (obj != null) return obj;
                }
            }
            catch { }
            return fallback();
        }

        private void SaveEncrypted<T>(string name, T obj)
        {
            try
            {
                byte[] plain = Encoding.UTF8.GetBytes(_json.Serialize(obj));
                byte[] encrypted = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(FilePath(name), encrypted);
            }
            catch { }
        }

        private bool _historyDirty;
        private readonly object _saveLock = new object();

        public void LoadAll()
        {
            Settings = LoadPlain("settings.json", () => new BrowserSettings());
            if (Settings.WhitelistedHosts == null) Settings.WhitelistedHosts = new List<string>();
            if (Settings.CustomBlockedDomains == null) Settings.CustomBlockedDomains = new List<string>();
            if (Settings.SitePermissions == null)
                Settings.SitePermissions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(Settings.AccentColorHex))
                Settings.AccentColorHex = "#FB542B";
            if (string.IsNullOrWhiteSpace(Settings.ThemePreset))
                Settings.ThemePreset = "Midnight";
            if (string.IsNullOrWhiteSpace(Settings.HomePageUrl))
                Settings.HomePageUrl = "aegis://newtab";
            if (Settings.WallpaperDimPercent < 0 || Settings.WallpaperDimPercent > 85)
                Settings.WallpaperDimPercent = 35;
            if (Settings.AutoSleepMinutes < 1) Settings.AutoSleepMinutes = 2;
            if (Settings.NewTabShortcuts == null || Settings.NewTabShortcuts.Count == 0)
            {
                Settings.NewTabShortcuts = new List<BookmarkItem>
                {
                    new BookmarkItem { Title = "Brave Search", Url = "https://search.brave.com" },
                    new BookmarkItem { Title = "DuckDuckGo", Url = "https://duckduckgo.com" },
                    new BookmarkItem { Title = "Wikipedia", Url = "https://it.wikipedia.org" },
                    new BookmarkItem { Title = "GitHub", Url = "https://github.com" },
                    new BookmarkItem { Title = "YouTube", Url = "https://www.youtube.com" },
                    new BookmarkItem { Title = "Reddit", Url = "https://www.reddit.com" }
                };
            }

            Bookmarks = LoadPlain("bookmarks.json", () => new List<BookmarkItem>
            {
                new BookmarkItem { Title = "Brave Search", Url = "https://search.brave.com" },
                new BookmarkItem { Title = "DuckDuckGo", Url = "https://duckduckgo.com" },
                new BookmarkItem { Title = "Wikipedia", Url = "https://en.wikipedia.org" },
                new BookmarkItem { Title = "GitHub", Url = "https://github.com" },
                new BookmarkItem { Title = "YouTube", Url = "https://www.youtube.com" }
            });

            // Migrate legacy plaintext history.json to DPAPI-encrypted history.dat if present
            string legacyHistory = FilePath("history.json");
            if (File.Exists(legacyHistory) && !File.Exists(FilePath("history.dat")))
            {
                History = LoadPlain("history.json", () => new List<HistoryItem>());
                SaveEncrypted("history.dat", History);
                try { File.Delete(legacyHistory); } catch { }
            }
            else
            {
                History = LoadEncrypted("history.dat", () => new List<HistoryItem>());
            }

            SavedSessionUrls = LoadEncrypted("session.dat", () => new List<string>());
            Stats = LoadPlain("stats.json", () => new ShieldStats());
        }

        public void SaveSettings() { SavePlain("settings.json", Settings); }
        public void SaveBookmarks() { SavePlain("bookmarks.json", Bookmarks); }
        public void SaveStats() { SavePlain("stats.json", Stats); }

        public void SaveSession(List<string> urls)
        {
            SavedSessionUrls = urls ?? new List<string>();
            SaveEncrypted("session.dat", SavedSessionUrls);
        }

        public void AddHistory(string title, string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return;

            // Avoid duplicate consecutive entries on SPA reloads or redirects
            if (History.Count > 0 && string.Equals(History[0].Url, url, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(title) && History[0].Title != title)
                {
                    History[0].Title = title;
                    _historyDirty = true;
                }
                return;
            }

            History.Insert(0, new HistoryItem
            {
                Title = string.IsNullOrWhiteSpace(title) ? url : title,
                Url = url,
                TimestampUtc = DateTime.UtcNow.ToString("o")
            });
            if (History.Count > 500)
                History.RemoveRange(500, History.Count - 500);
            _historyDirty = true;
        }

        public void FlushHistoryIfDirty()
        {
            if (!_historyDirty) return;
            _historyDirty = false;
            lock (_saveLock)
            {
                SaveEncrypted("history.dat", History);
            }
        }

        public void ClearHistory()
        {
            History.Clear();
            _historyDirty = false;
            lock (_saveLock)
            {
                SaveEncrypted("history.dat", History);
            }
        }

        public void ClearSession()
        {
            SavedSessionUrls.Clear();
            SaveEncrypted("session.dat", SavedSessionUrls);
        }
    }
}
