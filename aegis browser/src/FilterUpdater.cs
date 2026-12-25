using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace AegisBrowser
{
    public class FilterUpdateResult
    {
        public bool Success { get; set; }
        public int DomainsLoaded { get; set; }
        public string Message { get; set; }
    }

    public static class FilterUpdater
    {
        private static readonly string[] FilterSources = new[]
        {
            // Peter Lowe's Ad and Tracking Servers list (compact, high-signal, zero false positives)
            "https://pgl.yoyo.org/adservers/serverlist.php?hostformat=nohtml&showintro=0&mimetype=plaintext",
            // OISD Small (ABP/domain format, huge coverage, tuned for minimal breakage)
            "https://small.oisd.nl/",
            // Hagezi Light (modern ad/tracker/telemetry domains)
            "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/domains/light.txt",
            // StevenBlack Unified Hosts (adware + malware)
            "https://raw.githubusercontent.com/StevenBlack/hosts/master/hosts"
        };

        public static async Task<FilterUpdateResult> UpdateAsync(string outputPath)
        {
            return await Task.Run(() =>
            {
                HashSet<string> domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int sourcesOk = 0;

                try
                {
                    ServicePointManager.SecurityProtocol =
                        SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                }
                catch { }

                foreach (string url in FilterSources)
                {
                    try
                    {
                        using (WebClient wc = new WebClient())
                        {
                            wc.Encoding = Encoding.UTF8;
                            wc.Headers["User-Agent"] = "AegisBrowser/2.0";
                            string body = wc.DownloadString(url);
                            int parsed = ParseHostsOrDomains(body, domains);
                            if (parsed > 0) sourcesOk++;
                        }
                    }
                    catch { }
                }

                if (domains.Count == 0 || sourcesOk == 0)
                {
                    return new FilterUpdateResult
                    {
                        Success = false,
                        DomainsLoaded = 0,
                        Message = "Could not download community filter lists (check internet connection)."
                    };
                }

                try
                {
                    string dir = Path.GetDirectoryName(outputPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    using (StreamWriter sw = new StreamWriter(outputPath, false, Encoding.UTF8))
                    {
                        sw.WriteLine("# Aegis Browser remote blocklist - updated " + DateTime.UtcNow.ToString("u"));
                        sw.WriteLine("# Sources OK: " + sourcesOk + "/" + FilterSources.Length);
                        foreach (string d in domains)
                            sw.WriteLine(d);
                    }

                    return new FilterUpdateResult
                    {
                        Success = true,
                        DomainsLoaded = domains.Count,
                        Message = "Updated " + domains.Count.ToString("N0") + " domains from " + sourcesOk + " list(s)."
                    };
                }
                catch (Exception ex)
                {
                    return new FilterUpdateResult
                    {
                        Success = false,
                        DomainsLoaded = 0,
                        Message = "Failed to save filter list: " + ex.Message
                    };
                }
            });
        }

        private static int ParseHostsOrDomains(string raw, HashSet<string> output)
        {
            int added = 0;
            using (StringReader sr = new StringReader(raw))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("!") || line.StartsWith("[")) continue;
                    // Skip allowlist rules and cosmetic/element-hiding rules
                    if (line.StartsWith("@@") || line.Contains("##") || line.Contains("#@#") || line.Contains("#?#")) continue;

                    int commentIdx = line.IndexOf('#');
                    if (commentIdx > 0) line = line.Substring(0, commentIdx).Trim();

                    string domain = line;
                    if (line.StartsWith("0.0.0.0") || line.StartsWith("127.0.0.1"))
                    {
                        string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 2) continue;
                        domain = parts[1];
                    }
                    else if (line.StartsWith("||"))
                    {
                        // Adblock Plus / OISD format: ||example.com^ or ||example.com^$options
                        string body = line.Substring(2);
                        bool thirdPartyOnly = false;
                        int dollar = body.IndexOf('$');
                        if (dollar >= 0)
                        {
                            string opts = body.Substring(dollar + 1).ToLowerInvariant();
                            // Skip site-specific rules to avoid over-blocking
                            if (opts.Contains("domain=")) continue;
                            if (opts.Contains("third-party") || opts.Contains("3p")) thirdPartyOnly = true;
                            body = body.Substring(0, dollar);
                        }
                        int caret = body.IndexOf('^');
                        if (caret >= 0)
                        {
                            // Preserve simple host/path ABP rules for ShieldEngine. They
                            // cover tracker endpoints without a large rule interpreter.
                            if (caret < body.Length - 1)
                            {
                                if (body[caret + 1] == '/' && !body.Contains("*") && !body.Contains("$") && !thirdPartyOnly)
                                {
                                    string host = body.Substring(0, caret);
                                    if (host.Contains(".") && !host.Contains("/"))
                                    {
                                        if (output.Add("||" + body)) added++;
                                    }
                                }
                                continue;
                            }
                            body = body.Substring(0, caret);
                        }
                        if (body.Contains("/") || body.Contains("*")) continue;
                        domain = body.Trim().TrimEnd('.').ToLowerInvariant();
                        if (domain.Length < 4 || domain.Length > 120) continue;
                        if (domain == "localhost" || domain == "localhost.localdomain" || domain == "broadcasthost") continue;
                        if (!domain.Contains(".") || domain.Contains("/") || domain.Contains(" ") || domain.Contains("*") || domain.Contains("$") || domain.Contains("^")) continue;
                        if (output.Add(thirdPartyOnly ? ("||" + domain + "^$third-party") : domain)) added++;
                        continue;
                    }

                    domain = domain.Trim().TrimEnd('.').ToLowerInvariant();
                    if (domain.Length < 4 || domain.Length > 120) continue;
                    if (domain == "localhost" || domain == "localhost.localdomain" || domain == "broadcasthost") continue;
                    if (!domain.Contains(".") || domain.Contains("/") || domain.Contains(" ") || domain.Contains("*") || domain.Contains("$") || domain.Contains("^")) continue;

                    if (output.Add(domain)) added++;
                }
            }
            return added;
        }
    }
}
