using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace AegisBrowser
{
    public class UrlRiskReport
    {
        public bool IsSuspicious { get; set; }
        public string Reason { get; set; }
    }

    public class ShieldEngine
    {
        private readonly HashSet<string> _blockedDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HashSet<string>> _blockedPathsByDomain = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _whitelistedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _httpFallbackHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new object();

        private static readonly string[] TrackingParamNames = new[]
        {
            "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "utm_id", "utm_name",
            "fbclid", "gclid", "gclsrc", "dclid", "msclkid", "twclid", "yclid", "igshid",
            "mc_cid", "mc_eid", "_ga", "_gl", "_hsenc", "_hsmi", "hsctatracking",
            "mkt_tok", "ref_src", "ref_url", "spm", "vero_id", "vero_conv", "oly_enc_id", "oly_anon_id",
            "s_kwcid", "_openstat", "yclid", "rb_clickid", "wickedid", "irclickid", "epik", "sc_cid"
        };

        private static readonly HashSet<string> TrackingParamSet =
            new HashSet<string>(TrackingParamNames, StringComparer.OrdinalIgnoreCase);

        private static readonly string[] HighConfidenceAdSubstrings = new[]
        {
            "/pagead/", "/adsbygoogle", "/doubleclick", "/adserver", "/adservice",
            "/popunder", "/show_ads", "/adframe", "coinhive.min.js", "cryptonight.wasm", "webminer.js"
        };

        private static readonly string[] SuspiciousUrlSubstrings = new[]
        {
            "/pagead/", "/adsbygoogle", "/doubleclick", "/adserver", "/adservice",
            "/tracking/pixel", "/pixel.gif", "/beacon.js", "/popunder", "/pop.js",
            "/prebid", "/gpt.js", "/pubads", "/show_ads", "/adframe", "/adunit",
            "/adtag", "/ad-banner", "/banner-ad", "/ads/banner", "/vast.xml", "/vmap.xml",
            "/adsystem", "coinhive.min.js", "cryptonight.wasm", "webminer.js", "analytics.js",
            "/collect?", "/collect/", "/events?", "/pixel?", "/pixel/", "/track?", "/track/"
        };

        private static readonly string[] YouTubeAdEndpoints = new[]
        {
            "/pagead/",
            "/api/stats/ads",
            "/api/stats/watchtime",
            "/ptracking",
            "/get_midroll_info",
            "/youtubei/v1/player/ad_break",
            "/pcs/activeview",
            "/generate_204?ad",
            "/error_204?ad",
            "adunit=",
            "ad_type=",
            "adformat="
        };

        private static readonly string[] ImpersonatedBrands = new[]
        {
            "paypal", "apple", "microsoft", "google", "amazon", "netflix", "facebook",
            "instagram", "binance", "coinbase", "intesa", "unicredit", "poste", "bancomat", "spid"
        };

        private static readonly string[] LegitSuffixes = new[]
        {
            "paypal.com", "apple.com", "icloud.com", "microsoft.com", "live.com", "google.com",
            "amazon.com", "amazon.it", "netflix.com", "facebook.com", "instagram.com",
            "binance.com", "coinbase.com", "intesasanpaolo.com", "unicredit.it", "poste.it"
        };

        private static readonly HashSet<string> DangerousExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".msi", ".msp", ".bat", ".cmd", ".ps1", ".vbs", ".vbe",
            ".js", ".jse", ".wsf", ".wsh", ".hta", ".scr", ".pif", ".com", ".reg", ".cpl", ".lnk"
        };

        public int RuleCount
        {
            get
            {
                lock (_lock) return _blockedDomains.Count;
            }
        }

        public ShieldEngine(string builtInPath, string remotePath, BrowserSettings settings)
        {
            Reload(builtInPath, remotePath, settings);
        }

        public void Reload(string builtInPath, string remotePath, BrowserSettings settings)
        {
            lock (_lock)
            {
                _blockedDomains.Clear();
                _blockedPathsByDomain.Clear();
                LoadBlocklistFile(builtInPath);
                if (!string.IsNullOrEmpty(remotePath)) LoadBlocklistFile(remotePath);

                if (settings != null && settings.CustomBlockedDomains != null)
                {
                    foreach (string d in settings.CustomBlockedDomains)
                    {
                        string clean;
                        if (TryExtractBlockDomain(d, out clean)) _blockedDomains.Add(clean);
                    }
                }

                _whitelistedHosts.Clear();
                if (settings != null && settings.WhitelistedHosts != null)
                {
                    foreach (string h in settings.WhitelistedHosts)
                    {
                        string clean = NormalizeHost(h);
                        if (clean.Length > 0) _whitelistedHosts.Add(clean);
                    }
                }
            }
        }

        private void LoadBlocklistFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                foreach (string rawLine in File.ReadAllLines(path))
                {
                    string domain;
                    if (TryExtractBlockDomain(rawLine, out domain)) _blockedDomains.Add(domain);
                    else AddSimplePathRule(rawLine);
                }
            }
            catch { }
        }

        // Keeps the useful, unambiguous subset of ABP URL rules without loading a
        // heavyweight general-purpose rule engine.
        private void AddSimplePathRule(string rawLine)
        {
            if (string.IsNullOrWhiteSpace(rawLine)) return;
            string line = rawLine.Trim();
            if (!line.StartsWith("||") || line.IndexOf('$') >= 0 || line.IndexOf('*') >= 0) return;
            line = line.Substring(2).ToLowerInvariant();
            int separator = line.IndexOf('^');
            if (separator < 4 || separator >= line.Length - 1 || line[separator + 1] != '/') return;
            string domain = line.Substring(0, separator).TrimEnd('.');
            string path = line.Substring(separator + 1);
            if (!IsValidDomain(domain) || path.Length < 2 || path.IndexOf('^') >= 0) return;

            HashSet<string> paths;
            if (!_blockedPathsByDomain.TryGetValue(domain, out paths))
            {
                paths = new HashSet<string>(StringComparer.Ordinal);
                _blockedPathsByDomain.Add(domain, paths);
            }
            paths.Add(path);
        }

        // Accept only domain-wide rules: this keeps per-URL ABP syntax from accidentally
        // turning into an over-broad domain block while supporting hosts and ABP domain lists.
        private static bool TryExtractBlockDomain(string rawLine, out string domain)
        {
            domain = "";
            if (string.IsNullOrWhiteSpace(rawLine)) return false;
            string line = rawLine.Trim();
            if (line.StartsWith("#") || line.StartsWith("!") || line.StartsWith("@@")) return false;

            int comment = line.IndexOf('#');
            if (comment >= 0) line = line.Substring(0, comment).Trim();
            if (line.StartsWith("||"))
            {
                line = line.Substring(2);
                int separator = line.IndexOf('^');
                if (separator >= 0)
                {
                    // A path after ^ is a URL-specific rule, not a domain-wide rule.
                    if (separator < line.Length - 1 && line[separator + 1] != '$') return false;
                    line = line.Substring(0, separator);
                }
                int options = line.IndexOf('$');
                if (options >= 0) line = line.Substring(0, options);
            }
            else
            {
                string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                IPAddress address;
                if (parts.Length >= 2 && IPAddress.TryParse(parts[0], out address)) line = parts[1];
            }

            line = line.Trim().TrimEnd('.').ToLowerInvariant();
            if (!IsValidDomain(line)) return false;
            domain = line;
            return true;
        }

        private static bool IsValidDomain(string value)
        {
            if (value.Length < 4 || value.Length > 253 || !value.Contains(".") ||
                value.Contains("/") || value.Contains("*") || value.Contains("$") || value.Contains("^") ||
                value == "localhost" || value == "localhost.localdomain") return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (!(char.IsLetterOrDigit(c) || c == '.' || c == '-')) return false;
            }
            return true;
        }

        public static string NormalizeHost(string hostOrUrl)
        {
            if (string.IsNullOrWhiteSpace(hostOrUrl)) return "";
            string s = hostOrUrl.Trim();
            Uri uri;
            if (Uri.TryCreate(s, UriKind.Absolute, out uri))
                s = uri.Host;
            s = s.ToLowerInvariant().TrimEnd('.');
            if (s.StartsWith("www.")) s = s.Substring(4);
            return s;
        }

        public static bool IsDangerousDownloadFile(string fileNameOrPath)
        {
            if (string.IsNullOrWhiteSpace(fileNameOrPath)) return false;
            string ext = Path.GetExtension(fileNameOrPath);
            return !string.IsNullOrEmpty(ext) && DangerousExtensions.Contains(ext);
        }

        public UrlRiskReport AnalyzeUrlRisk(string url)
        {
            UrlRiskReport report = new UrlRiskReport { IsSuspicious = false, Reason = "" };
            if (string.IsNullOrWhiteSpace(url)) return report;

            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return report;

            string host = uri.Host.ToLowerInvariant();
            if (host.Length == 0 || host == "localhost" || host == "127.0.0.1") return report;

            // 1. Punycode / IDN homograph check
            if (host.Contains("xn--"))
            {
                report.IsSuspicious = true;
                report.Reason = "Internationalized (punycode) domain — verify carefully for lookalike characters.";
                return report;
            }

            // 2. Direct IP address login page check
            IPAddress ip;
            if (IPAddress.TryParse(host, out ip) &&
                (uri.AbsolutePath.ToLowerInvariant().Contains("login") ||
                 uri.AbsolutePath.ToLowerInvariant().Contains("verify") ||
                 uri.AbsolutePath.ToLowerInvariant().Contains("account")))
            {
                report.IsSuspicious = true;
                report.Reason = "Login/account page hosted on a raw IP address instead of a domain name.";
                return report;
            }

            // 3. Brand impersonation in subdomain/typo host
            bool isKnownLegit = false;
            for (int i = 0; i < LegitSuffixes.Length; i++)
            {
                string legit = LegitSuffixes[i];
                if (host == legit || host.EndsWith("." + legit))
                {
                    isKnownLegit = true;
                    break;
                }
            }
            if (!isKnownLegit)
            {
                string[] labels = host.Split('.');
                if (labels.Length >= 4)
                {
                    for (int i = 0; i < ImpersonatedBrands.Length; i++)
                    {
                        if (host.Contains(ImpersonatedBrands[i]))
                        {
                            report.IsSuspicious = true;
                            report.Reason = "Possible phishing subdomain mimicking \"" + ImpersonatedBrands[i] + "\".";
                            return report;
                        }
                    }
                }
            }

            return report;
        }

        public bool IsHostWhitelisted(string hostOrUrl)
        {
            string h = NormalizeHost(hostOrUrl);
            if (h.Length == 0) return false;
            lock (_lock) return _whitelistedHosts.Contains(h);
        }

        public void SetHostWhitelisted(string hostOrUrl, bool whitelisted, BrowserSettings settings)
        {
            string h = NormalizeHost(hostOrUrl);
            if (h.Length == 0) return;
            lock (_lock)
            {
                if (whitelisted)
                {
                    _whitelistedHosts.Add(h);
                    if (!settings.WhitelistedHosts.Contains(h))
                        settings.WhitelistedHosts.Add(h);
                }
                else
                {
                    _whitelistedHosts.Remove(h);
                    settings.WhitelistedHosts.RemoveAll(x => NormalizeHost(x) == h);
                }
            }
        }

        public void AllowHttpFallback(string hostOrUrl)
        {
            string h = NormalizeHost(hostOrUrl);
            if (h.Length == 0) return;
            lock (_lock) _httpFallbackHosts.Add(h);
        }

        public bool ShouldBlockRequest(string requestUrl, string pageUrl, out string reason)
        {
            reason = null;
            if (string.IsNullOrEmpty(requestUrl)) return false;

            Uri reqUri;
            if (!Uri.TryCreate(requestUrl, UriKind.Absolute, out reqUri)) return false;
            if (reqUri.Scheme != "http" && reqUri.Scheme != "https") return false;

            string reqHost = reqUri.Host.ToLowerInvariant();
            string pageHost = string.IsNullOrEmpty(pageUrl) ? "" : NormalizeHost(pageUrl);

            lock (_lock)
            {
                if (pageHost.Length > 0 && _whitelistedHosts.Contains(pageHost))
                    return false;

                string candidate = reqHost;
                while (candidate.Length > 0)
                {
                    if (_blockedDomains.Contains(candidate))
                    {
                        reason = candidate;
                        return true;
                    }
                    int dot = candidate.IndexOf('.');
                    if (dot < 0 || dot == candidate.Length - 1) break;
                    candidate = candidate.Substring(dot + 1);
                }

                foreach (KeyValuePair<string, HashSet<string>> entry in _blockedPathsByDomain)
                {
                    if (reqHost != entry.Key && !reqHost.EndsWith("." + entry.Key, StringComparison.Ordinal)) continue;
                    foreach (string path in entry.Value)
                    {
                        if (reqUri.PathAndQuery.StartsWith(path, StringComparison.OrdinalIgnoreCase))
                        {
                            reason = entry.Key + path;
                            return true;
                        }
                    }
                }
            }

            string lowerPath = reqUri.PathAndQuery.ToLowerInvariant();

            // YouTube first-party & googlevideo ad endpoints
            if (reqHost.Contains("youtube.com") || reqHost.Contains("youtube-nocookie.com"))
            {
                for (int i = 0; i < YouTubeAdEndpoints.Length; i++)
                {
                    if (lowerPath.Contains(YouTubeAdEndpoints[i]))
                    {
                        reason = "yt:" + YouTubeAdEndpoints[i];
                        return true;
                    }
                }
            }
            if (reqHost.Contains("googlevideo.com") &&
                (lowerPath.Contains("&oad=") || lowerPath.Contains("?oad=") ||
                 lowerPath.Contains("&ad_type=") || lowerPath.Contains("&adformat=")))
            {
                reason = "yt:adstream";
                return true;
            }

            for (int i = 0; i < HighConfidenceAdSubstrings.Length; i++)
            {
                if (lowerPath.Contains(HighConfidenceAdSubstrings[i]))
                {
                    reason = HighConfidenceAdSubstrings[i];
                    return true;
                }
            }

            for (int i = 0; i < SuspiciousUrlSubstrings.Length; i++)
            {
                if (lowerPath.Contains(SuspiciousUrlSubstrings[i]))
                {
                    if (string.IsNullOrEmpty(pageHost) || !IsSameSite(reqHost, pageHost))
                    {
                        reason = SuspiciousUrlSubstrings[i];
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsSameSite(string requestHost, string pageHost)
        {
            string request = NormalizeHost(requestHost);
            string page = NormalizeHost(pageHost);
            return request == page || request.EndsWith("." + page, StringComparison.Ordinal);
        }

        public string StripTrackingParameters(string url, out int strippedCount)
        {
            strippedCount = 0;
            if (string.IsNullOrWhiteSpace(url)) return url;

            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return url;
            if (string.IsNullOrEmpty(uri.Query) || uri.Query.Length <= 1) return url;

            string query = uri.Query.Substring(1);
            string[] pairs = query.Split('&');
            StringBuilder kept = new StringBuilder();

            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i];
                if (pair.Length == 0) continue;
                int eq = pair.IndexOf('=');
                string key = eq >= 0 ? pair.Substring(0, eq) : pair;
                string decodedKey = key;
                try { decodedKey = Uri.UnescapeDataString(key); } catch { }
                if (TrackingParamSet.Contains(decodedKey))
                {
                    strippedCount++;
                }
                else
                {
                    if (kept.Length > 0) kept.Append('&');
                    kept.Append(pair);
                }
            }

            if (strippedCount == 0) return url;

            UriBuilder ub = new UriBuilder(uri);
            ub.Query = kept.ToString();
            return ub.Uri.AbsoluteUri;
        }

        public string TryUpgradeToHttps(string url, out bool upgraded)
        {
            upgraded = false;
            if (string.IsNullOrWhiteSpace(url)) return url;
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return url;

            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return url;

            string host = uri.Host.ToLowerInvariant();
            if (host == "localhost" || host == "127.0.0.1" || host == "::1")
                return url;

            IPAddress ip;
            if (IPAddress.TryParse(host, out ip))
                return url;

            lock (_lock)
            {
                if (_httpFallbackHosts.Contains(NormalizeHost(host)))
                    return url;
            }

            UriBuilder ub = new UriBuilder(uri);
            ub.Scheme = "https";
            if (ub.Port == 80) ub.Port = -1;
            upgraded = true;
            return ub.Uri.AbsoluteUri;
        }

        public static string BuildPrivacyInjectionScript(bool antiFingerprint, bool cosmeticFiltering)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("(function() {");
            sb.AppendLine("  if (window.__aegisShieldInjected) return;");
            sb.AppendLine("  window.__aegisShieldInjected = true;");
            sb.AppendLine("  if (document.title.includes('Nuova Scheda')) return;");
            sb.AppendLine("  if (document.querySelector('meta[name=\"aegis-page\"][content=\"newtab\"]')) return;");
            sb.AppendLine(@"
  try {
    // Modalita scura: solo nella pagina principale e solo se il sito e ancora chiaro
    if (window.top === window) {
      if (location.href.includes('aegis://newtab')) return;
      const luce = el => {
        const c = el && getComputedStyle(el).backgroundColor.match(/[\d.]+/g);
        if (!c || (c.length > 3 && +c[3] === 0)) return null;
        return (0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]) / 255;
      };
      const scurisci = () => {
        const old = document.getElementById('__aegis_dark');
        if (old) old.remove();
        if (/(^|\.)youtube\.com$/.test(location.hostname)) {
          document.documentElement.setAttribute('dark', '');
          return;
        }
        let l = luce(document.body);
        if (l === null) l = luce(document.documentElement);
        if (l !== null && l < 0.5) return;
        const dark = document.createElement('style');
        dark.id = '__aegis_dark';
        dark.textContent = 'html{background:#111!important;filter:invert(1) hue-rotate(180deg)}img,video,canvas,iframe[src*=youtube]{filter:invert(1) hue-rotate(180deg)!important}';
        (document.head || document.documentElement).appendChild(dark);
      };
      document.addEventListener('DOMContentLoaded', scurisci, { once: true });
      window.addEventListener('load', scurisci, { once: true });
    }
  } catch(_) {}");

            if (antiFingerprint)
            {
                sb.AppendLine(@"
  try {
    // Global Privacy Control & Do Not Track
    Object.defineProperty(navigator, 'globalPrivacyControl', { get: () => true, configurable: true });
    Object.defineProperty(navigator, 'doNotTrack', { get: () => '1', configurable: true });
    Object.defineProperty(navigator, 'webdriver', { get: () => false, configurable: true });
    // Normalize hardware fingerprinting entropy
    const hw = Math.min(navigator.hardwareConcurrency || 4, 4);
    Object.defineProperty(navigator, 'hardwareConcurrency', { get: () => hw, configurable: true });
    if ('deviceMemory' in navigator) {
      Object.defineProperty(navigator, 'deviceMemory', { get: () => 4, configurable: true });
    }
    // Disable Battery Status API tracking
    if (typeof navigator.getBattery === 'function') {
      navigator.getBattery = () => Promise.reject(new Error('Blocked by Aegis'));
    }
    // Block navigator.sendBeacon tracking pings
    if (typeof navigator.sendBeacon === 'function') {
      const origBeacon = navigator.sendBeacon.bind(navigator);
      navigator.sendBeacon = function(url, data) {
        const u = String(url || '').toLowerCase();
        if (/(analytics|track|telemetry|collect|pixel|beacon|events|metrics|stats)/.test(u)) return true;
        return origBeacon(url, data);
      };
    }
    // Mask WebGL renderer/vendor strings
    const patchWebGL = (proto) => {
      if (!proto || !proto.getParameter) return;
      const orig = proto.getParameter;
      proto.getParameter = function(p) {
        if (p === 37445) return 'Aegis Shield Vendor';
        if (p === 37446) return 'Aegis Shield Renderer';
        return orig.apply(this, arguments);
      };
    };
    if (typeof WebGLRenderingContext !== 'undefined') patchWebGL(WebGLRenderingContext.prototype);
    if (typeof WebGL2RenderingContext !== 'undefined') patchWebGL(WebGL2RenderingContext.prototype);
    // Subtle per-session canvas noise
    const seed = (sessionStorage.getItem('__aegis_seed') || String(Math.floor(Math.random() * 100000)));
    try { sessionStorage.setItem('__aegis_seed', seed); } catch(_) {}
    const shift = (parseInt(seed, 10) % 3) + 1;
    const origToDataURL = HTMLCanvasElement.prototype.toDataURL;
    HTMLCanvasElement.prototype.toDataURL = function() {
      try {
        const ctx = this.getContext('2d');
        if (ctx && this.width > 0 && this.height > 0 && this.width <= 320 && this.height <= 160) {
          const img = ctx.getImageData(0, 0, Math.min(4, this.width), Math.min(4, this.height));
          if (img && img.data && img.data.length > 0) {
            img.data[0] = (img.data[0] + shift) % 256;
            ctx.putImageData(img, 0, 0);
          }
        }
      } catch(_) {}
      return origToDataURL.apply(this, arguments);
    };
  } catch (e) {}");
            }

            if (cosmeticFiltering)
            {
                sb.AppendLine(@"
  try {
    const css = `
      ins.adsbygoogle,
      .adsbygoogle,
      [id^='google_ads_iframe'],
      [id^='div-gpt-ad'],
      [class*='sponsored-ad'],
      [class*='ad-container'],
      [class*='ad-banner'],
      [class*='ad-slot'],
      [class*='ad-wrapper'],
      [data-ad-slot],
      [data-google-query-id],
      iframe[src*='doubleclick.net'],
      iframe[src*='googlesyndication.com'],
      .taboola-widget,
      .outbrain-widget,
      #taboola-below-article-thumbnails,
      .OUTBRAIN,
      .trc_rbox_container,
      #onetrust-consent-sdk,
      #CybotCookiebotDialog,
      .cc-window,
      .cookie-banner,
      #cookie-law-info-bar,
      .qc-cmp2-container {
        display: none !important;
        visibility: hidden !important;
        height: 0 !important;
        min-height: 0 !important;
        pointer-events: none !important;
      }
    `;
    const inject = () => {
      if (document.getElementById('__aegis_cosmetic')) return;
      const style = document.createElement('style');
      style.id = '__aegis_cosmetic';
      style.textContent = css;
      const root = document.head || document.documentElement;
      if (root) root.appendChild(style);
    };
    inject();
    document.addEventListener('DOMContentLoaded', inject, { once: true });
  } catch (e) {}");
            }

            // Dedicated lightweight YouTube AdBlocker (runs only on youtube.com)
            sb.AppendLine(@"
  try {
    const host = (location.hostname || '').toLowerCase();
    if (host.includes('youtube.com') || host.includes('youtu.be')) {
      // 0. Prevent YouTube Service Worker from bypassing network/fetch ad filters
      try {
        if (navigator.serviceWorker) {
          if (typeof navigator.serviceWorker.getRegistrations === 'function') {
            navigator.serviceWorker.getRegistrations().then(regs => {
              for (const r of regs) { try { r.unregister(); } catch(_) {} }
            }).catch(() => {});
          }
          navigator.serviceWorker.register = () => Promise.reject(new Error('Blocked by Aegis'));
        }
      } catch(_) {}

      // 1. Hide YouTube promoted/banner/sidebar ad elements via CSS (keep skip button clickable)
      const ytCss = `
        ytd-ad-slot-renderer,
        ytd-in-feed-ad-layout-renderer,
        ytd-banner-promo-renderer,
        ytd-banner-promo-renderer-background,
        ytd-promoted-sparkles-web-renderer,
        ytd-promoted-video-renderer,
        ytd-display-ad-renderer,
        ytd-companion-slot-renderer,
        ytd-action-companion-ad-renderer,
        ytd-statement-banner-renderer,
        ytd-search-pyv-renderer,
        ytd-rich-item-renderer:has(ytd-ad-slot-renderer),
        #masthead-ad,
        #player-ads,
        .ytp-ad-overlay-container,
        .ytp-ad-message-container,
        .ytp-ad-image-overlay,
        .ytp-ad-text-overlay,
        .ytp-ad-persistent-progress-bar-container,
        .html5-video-player.ad-showing video,
        .html5-video-player.ad-interrupting video,
        ytd-engagement-panel-section-list-renderer[target-id='engagement-panel-ads'],
        ytm-promoted-sparkles-web-renderer,
        ytd-mealbar-promo-renderer,
        yt-mealbar-promo-renderer,
        ad-slot-renderer,
        ytmusic-mealbar-promo-renderer,
        ytmusic-statement-banner-renderer,
        ytmusic-popup-container ytmusic-upsell-dialog-renderer,
        ytd-enforcement-message-view-model,
        tp-yt-paper-dialog:has(ytd-enforcement-message-view-model) {
          display: none !important;
          visibility: hidden !important;
          height: 0 !important;
          min-height: 0 !important;
          opacity: 0 !important;
          pointer-events: none !important;
        }
      `;
      const addYtCss = () => {
        if (document.getElementById('__aegis_yt_css')) return;
        const st = document.createElement('style');
        st.id = '__aegis_yt_css';
        st.textContent = ytCss;
        const root = document.head || document.documentElement;
        if (root) root.appendChild(st);
      };
      addYtCss();
      document.addEventListener('DOMContentLoaded', addYtCss, { once: true });

      // 2. Deep recursive json-prune (matches uBlock Origin / Brave YouTube rules)
      const AD_OBJECT_KEYS = [
        'adPlacements', 'playerAds', 'adSlots', 'adBreakHeartbeatParams',
        'adBreakParams', 'ssapConfig', 'adThrottled', 'adSafetyReason', 'playerAdParams'
      ];
      const AD_RENDERER_KEYS = [
        'adSlotRenderer', 'inFeedAdLayoutRenderer', 'promotedSparklesWebRenderer',
        'promotedVideoRenderer', 'displayAdRenderer', 'bannerPromoRenderer'
      ];
      const isAdItem = (item) => {
        if (!item || typeof item !== 'object') return false;
        return AD_RENDERER_KEYS.some(k => k in item);
      };

      const stripAdsObj = (obj) => {
        if (!obj || typeof obj !== 'object') return obj;

        if (Array.isArray(obj)) {
          for (let i = obj.length - 1; i >= 0; i--) {
            if (isAdItem(obj[i])) obj.splice(i, 1);
            else stripAdsObj(obj[i]);
          }
        } else {
          for (const k of AD_OBJECT_KEYS) {
            if (k in obj) delete obj[k];
          }
          if (obj.enforcementMessageViewModel) delete obj.enforcementMessageViewModel;
          for (const k in obj) {
            stripAdsObj(obj[k]);
          }
        }
        return obj;
      };

      // Intercept responses more safely
      const origJsonParse = JSON.parse;
      JSON.parse = function(text) {
        const res = origJsonParse.apply(this, arguments);
        if (typeof res === 'object' && res !== null) stripAdsObj(res);
        return res;
      };

      const origRespJson = Response.prototype.json;
      Response.prototype.json = async function() {
        const data = await origRespJson.apply(this, arguments);
        if (hasAdKeys(data)) return stripAdsObj(data, 0);
        return data;
      };

      const origRespText = Response.prototype.text;
      Response.prototype.text = async function() {
        const txt = await origRespText.apply(this, arguments);
        if (txt && (txt.includes('adPlacements') || txt.includes('playerAds') || txt.includes('adSlots') || txt.includes('adSlotRenderer') || txt.includes('enforcementMessageViewModel'))) {
          try {
            const parsed = origJsonParse(txt);
            stripAdsObj(parsed, 0);
            return JSON.stringify(parsed);
          } catch(_) {}
        }
        return txt;
      };

      // Intercept XMLHttpRequest (both responseText and response)
      const YT_API_RE = /\/youtubei\/v1\/(player|next|browse|search|reel\/|get_watch|music\/)/;
      try {
        const origXhrOpen = XMLHttpRequest.prototype.open;
        XMLHttpRequest.prototype.open = function(method, url) {
          this.__aegisUrl = String(url || '');
          return origXhrOpen.apply(this, arguments);
        };
        const origRespTextDesc = Object.getOwnPropertyDescriptor(XMLHttpRequest.prototype, 'responseText');
        if (origRespTextDesc && origRespTextDesc.get) {
          Object.defineProperty(XMLHttpRequest.prototype, 'responseText', {
            configurable: true,
            get: function() {
              const txt = origRespTextDesc.get.call(this);
              if (this.readyState === 4 && this.__aegisUrl && YT_API_RE.test(this.__aegisUrl)) {
                try {
                  const parsed = origJsonParse(txt);
                  stripAdsObj(parsed, 0);
                  return JSON.stringify(parsed);
                } catch(_) {}
              }
              return txt;
            }
          });
        }
        const origRespDesc = Object.getOwnPropertyDescriptor(XMLHttpRequest.prototype, 'response');
        if (origRespDesc && origRespDesc.get) {
          Object.defineProperty(XMLHttpRequest.prototype, 'response', {
            configurable: true,
            get: function() {
              const val = origRespDesc.get.call(this);
              if (this.readyState === 4 && this.__aegisUrl && YT_API_RE.test(this.__aegisUrl)) {
                if (typeof val === 'string') {
                  try {
                    const parsed = origJsonParse(val);
                    stripAdsObj(parsed, 0);
                    return JSON.stringify(parsed);
                  } catch(_) {}
                } else if (val && typeof val === 'object' && hasAdKeys(val)) {
                  return stripAdsObj(val, 0);
                }
              }
              return val;
            }
          });
        }
      } catch(_) {}

      const origFetch = window.fetch;
      if (typeof origFetch === 'function') {
        window.fetch = async function(input, init) {
          const url = typeof input === 'string' ? input : (input && input.url ? input.url : String(input || ''));
          if (url.includes('/pagead/') || url.includes('/api/stats/ads') || url.includes('/player/ad_break') || url.includes('/get_midroll_info') || url.includes('/ptracking') || url.includes('/pcs/activeview')) {
            return new Response('{}', { status: 200, headers: { 'Content-Type': 'application/json' } });
          }
          const res = await origFetch.apply(this, arguments);
          try {
            if (YT_API_RE.test(url)) {
              const clone = res.clone();
              const rawTxt = await origRespText.call(clone);
              const data = origJsonParse(rawTxt);
              stripAdsObj(data, 0);
              const cleanHeaders = new Headers(res.headers);
              cleanHeaders.delete('content-encoding');
              cleanHeaders.delete('content-length');
              cleanHeaders.set('content-type', 'application/json; charset=utf-8');
              return new Response(JSON.stringify(data), {
                status: res.status,
                statusText: res.statusText,
                headers: cleanHeaders
              });
            }
          } catch(_) {}
          return res;
        };
      }

      // 3. Instant MutationObserver + fast skip/fast-forward fallback for any SSAI/mid-roll ad
      let wasMutedByShield = false;
      let prevRateBeforeAd = 1;
      let rateChangedByShield = false;
      const skipSelectors = [
        '.ytp-skip-ad-button',
        '.ytp-ad-skip-button',
        '.ytp-ad-skip-button-modern',
        '.ytp-ad-skip-button-slot button',
        '.ytp-ad-overlay-close-button',
        '.ytp-ad-skip-button-text',
        '[id^=""skip-button""] button',
        'button[class*=""ytp-skip""]',
        '#movie_player button[aria-label*=""Salta""]',
        '#movie_player button[aria-label*=""Skip""]',
        '.html5-video-player button[aria-label*=""Salta""]',
        '.html5-video-player button[aria-label*=""Skip""]'
      ];
      const handleYtAds = () => {
        try {
          const cards = document.querySelectorAll('ytd-rich-item-renderer,ytd-video-renderer,ytd-compact-video-renderer');
          for (let i = 0; i < cards.length; i++) {
            const text = cards[i].textContent || '';
            if (text.indexOf('Sponsorizzato') >= 0 || text.indexOf('Sponsored') >= 0) cards[i].remove();
          }
          const player = document.querySelector('.html5-video-player.ad-showing, .html5-video-player.ad-interrupting') || document.querySelector('#movie_player, .html5-video-player');
          const videos = player ? player.querySelectorAll('video') : document.querySelectorAll('video');
          const video = (player && player.querySelector('video.html5-main-video')) || (videos.length > 0 ? videos[0] : null);
          const isAd = (player && (player.classList.contains('ad-showing') || player.classList.contains('ad-interrupting'))) ||
                       !!document.querySelector('.ytp-ad-player-overlay, .ytp-ad-player-overlay-layout, .ytp-ad-preview-container, .ytp-ad-duration-remaining');

          for (let i = 0; i < skipSelectors.length; i++) {
            const btn = document.querySelector(skipSelectors[i]);
            if (btn) {
              try { btn.click(); } catch(_) {}
              try { btn.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, view: window })); } catch(_) {}
            }
          }

          if (isAd && video) {
            try { if (player && typeof player.skipAd === 'function') player.skipAd(); } catch(_) {}
            try { if (!video.muted) { video.muted = true; wasMutedByShield = true; } } catch(_) {}
            try {
              if (!rateChangedByShield) {
                prevRateBeforeAd = video.playbackRate || 1;
                rateChangedByShield = true;
              }
              if (video.playbackRate < 16) video.playbackRate = 16;
            } catch(_) {}
            try {
              if (isFinite(video.duration) && video.duration > 0.2 && video.duration < 180) {
                if (video.currentTime < video.duration - 0.05) {
                  video.currentTime = Math.max(0, video.duration - 0.05);
                  if (player && typeof player.seekTo === 'function') player.seekTo(video.duration, true);
                }
              }
            } catch(_) {}
          } else if (video) {
            if (wasMutedByShield) {
              try { video.muted = false; } catch(_) {}
              wasMutedByShield = false;
            }
            if (rateChangedByShield) {
              try { video.playbackRate = prevRateBeforeAd || 1; } catch(_) {}
              rateChangedByShield = false;
            }
          }

          const enforcement = document.querySelector('ytd-enforcement-message-view-model');
          if (enforcement) {
            const dialog = enforcement.closest('tp-yt-paper-dialog');
            if (dialog) dialog.remove();
            const backdrop = document.querySelector('tp-yt-iron-overlay-backdrop');
            if (backdrop) backdrop.remove();
            if (video && video.paused) { try { video.play(); } catch(_) {} }
          }
        } catch(_) {}
      };

      setInterval(handleYtAds, 300);
    }
  } catch (e) {}");

            sb.AppendLine("})();");
            return sb.ToString();
        }
    }
}
