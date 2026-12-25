using System;
using System.IO;
using System.Net;
using System.Text;

namespace AegisBrowser
{
    public static class NewTabRenderer
    {
        private static readonly string[] TilePalette = new[]
        {
            "#FB542B", "#6366F1", "#10B981", "#E11D48", "#0EA5E9", "#F59E0B", "#8B5CF6", "#14B8A6"
        };

        public static string Render(string templatePath, DataStore store, ShieldEngine engine, long ramMb)
        {
            string html = File.Exists(templatePath)
                ? File.ReadAllText(templatePath)
                : "<html><body style='background:#0b0d14;color:#fff;font-family:Segoe UI;padding:40px'><h1>Aegis Browser</h1></body></html>";

            string accent = string.IsNullOrWhiteSpace(store.Settings.AccentColorHex) ? "#FB542B" : store.Settings.AccentColorHex;
            string wallName = store.Settings.WallpaperFileName ?? "";
            string wallPath = wallName.Length > 0
                ? Path.Combine(store.DataDirectory, "wallpapers", wallName)
                : "";

            bool hasWall = wallName.Length > 0 && File.Exists(wallPath);
            string bgCss = hasWall
                ? "url('https://aegis.local/" + Uri.EscapeDataString(wallName) + "')"
                : "radial-gradient(circle at 20% 15%, #1e1830 0%, #0b0d14 48%, #090b10 100%)";
            int dimPct = Math.Max(0, Math.Min(85, store.Settings.WallpaperDimPercent));
            double dimAlpha = dimPct / 100.0;
            string scrimCss = hasWall && dimPct > 0
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "rgba(8, 10, 16, {0:0.00})", dimAlpha)
                : "transparent";

            StringBuilder scHtml = new StringBuilder();
            if (store.Settings.NewTabShortcuts != null)
            {
                for (int i = 0; i < store.Settings.NewTabShortcuts.Count; i++)
                {
                    BookmarkItem bm = store.Settings.NewTabShortcuts[i];
                    string safeTitle = WebUtility.HtmlEncode(bm.Title ?? "Sito");
                    string safeUrl = WebUtility.HtmlEncode(bm.Url ?? "https://");
                    string letter = !string.IsNullOrWhiteSpace(bm.Title) ? bm.Title.Trim().Substring(0, 1).ToUpperInvariant() : "•";
                    string col = TilePalette[i % TilePalette.Length];
                    scHtml.AppendFormat(
                        "<a class='tile' href='{0}'><div class='tile-badge' style='background:{1}'>{2}</div><div class='tile-lbl'>{3}</div></a>",
                        safeUrl, col, WebUtility.HtmlEncode(letter), safeTitle);
                }
            }

            html = html.Replace("{{ACCENT_HEX}}", accent);
            html = html.Replace("{{BACKGROUND_CSS}}", bgCss);
            html = html.Replace("{{SCRIM_CSS}}", scrimCss);
            html = html.Replace("{{TOTAL_BLOCKED}}", store.Stats.TotalBlocked.ToString("N0"));
            html = html.Replace("{{DATA_SAVED}}", store.Stats.FormatBytesSaved());
            html = html.Replace("{{RULES_COUNT}}", engine.RuleCount.ToString("N0"));
            html = html.Replace("{{RAM_MB}}", ramMb.ToString());
            html = html.Replace("{{ENGINE_NAME}}", store.Settings.GetSearchEngineDisplayName());
            html = html.Replace("{{SEARCH_TEMPLATE}}", store.Settings.GetSearchTemplate());
            html = html.Replace("{{AUTO_SLEEP}}", store.Settings.AutoSleepTabs ? store.Settings.AutoSleepMinutes + " min" : "Disattiva");
            html = html.Replace("{{CLOCK_CLASS}}", store.Settings.ShowNewTabClock ? "" : "hidden");
            html = html.Replace("{{STATS_CLASS}}", store.Settings.ShowNewTabStats ? "" : "hidden");
            html = html.Replace("{{SHORTCUTS_CLASS}}", store.Settings.ShowNewTabShortcuts ? "" : "hidden");
            html = html.Replace("{{SHORTCUTS_HTML}}", scHtml.ToString());
            return html;
        }
    }
}
