using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VoltDock.Services
{
    public enum UpdateCheckStatus
    {
        UpToDate,
        UpdateAvailable,
        Failed
    }

    public sealed class UpdateCheckResult
    {
        public UpdateCheckStatus Status { get; }
        public string CurrentVersion { get; }
        public string? LatestTag { get; }
        public string? ReleaseUrl { get; }
        public string? Highlights { get; }
        public string? ErrorMessage { get; }
        public string? ETag { get; }
        public bool IsRateLimited { get; }
        public bool FromNotModified { get; }

        public UpdateCheckResult(
            UpdateCheckStatus status,
            string currentVersion,
            string? latestTag = null,
            string? releaseUrl = null,
            string? highlights = null,
            string? errorMessage = null,
            string? etag = null,
            bool isRateLimited = false,
            bool fromNotModified = false)
        {
            Status = status;
            CurrentVersion = currentVersion;
            LatestTag = latestTag;
            ReleaseUrl = releaseUrl;
            Highlights = highlights;
            ErrorMessage = errorMessage;
            ETag = etag;
            IsRateLimited = isRateLimited;
            FromNotModified = fromNotModified;
        }
    }

    public static class UpdateChecker
    {
        public const string RepoLatestReleaseApi = "https://api.github.com/repos/rain8908/VoltDock/releases/latest";
        public const string RepoReleasesPage = "https://github.com/rain8908/VoltDock/releases";

        private static readonly HttpClient SharedClient = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(8)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"VoltDock/{GetCurrentVersionString()}");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return client;
        }

        public static string GetCurrentVersionString()
        {
            Version? v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v != null && (v.Major > 0 || v.Minor > 0))
            {
                return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
            }
            return "2.3.0";
        }

        public static async Task<UpdateCheckResult> CheckLatestAsync(string? cachedEtag = null, CancellationToken ct = default)
        {
            string current = GetCurrentVersionString();
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, RepoLatestReleaseApi);
                if (!string.IsNullOrWhiteSpace(cachedEtag) && EntityTagHeaderValue.TryParse(cachedEtag.Trim(), out EntityTagHeaderValue? etagHeader))
                {
                    req.Headers.IfNoneMatch.Add(etagHeader);
                }

                using HttpResponseMessage resp = await SharedClient.SendAsync(req, ct).ConfigureAwait(false);
                string? responseEtag = resp.Headers.ETag?.ToString();

                if (resp.StatusCode == HttpStatusCode.NotModified)
                {
                    return new UpdateCheckResult(
                        UpdateCheckStatus.UpToDate,
                        current,
                        etag: responseEtag ?? cachedEtag,
                        fromNotModified: true);
                }

                if (resp.StatusCode == HttpStatusCode.Forbidden || (int)resp.StatusCode == 429)
                {
                    bool rateLimited = (int)resp.StatusCode == 429
                        || (resp.Headers.TryGetValues("X-RateLimit-Remaining", out var rem) && string.Equals(string.Join("", rem).Trim(), "0", StringComparison.Ordinal));
                    return new UpdateCheckResult(
                        UpdateCheckStatus.Failed,
                        current,
                        errorMessage: rateLimited ? "GitHub API rate limit reached (HTTP 403/429)" : $"HTTP {(int)resp.StatusCode}",
                        isRateLimited: rateLimited);
                }

                if (!resp.IsSuccessStatusCode)
                {
                    return new UpdateCheckResult(UpdateCheckStatus.Failed, current, errorMessage: $"HTTP {(int)resp.StatusCode}");
                }

                string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(json);
                JsonElement root = doc.RootElement;

                string tag = root.TryGetProperty("tag_name", out JsonElement tagEl) ? (tagEl.GetString() ?? string.Empty).Trim() : string.Empty;
                string url = root.TryGetProperty("html_url", out JsonElement urlEl) ? (urlEl.GetString() ?? RepoReleasesPage).Trim() : RepoReleasesPage;
                string body = root.TryGetProperty("body", out JsonElement bodyEl) ? (bodyEl.GetString() ?? string.Empty) : string.Empty;

                if (string.IsNullOrWhiteSpace(tag))
                {
                    return new UpdateCheckResult(UpdateCheckStatus.Failed, current, errorMessage: "Missing tag_name");
                }

                if (IsNewerVersion(current, tag))
                {
                    return new UpdateCheckResult(
                        UpdateCheckStatus.UpdateAvailable,
                        current,
                        latestTag: tag,
                        releaseUrl: string.IsNullOrWhiteSpace(url) ? RepoReleasesPage : url,
                        highlights: ExtractReleaseHighlights(body),
                        etag: responseEtag);
                }

                return new UpdateCheckResult(UpdateCheckStatus.UpToDate, current, latestTag: tag, releaseUrl: url, etag: responseEtag);
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult(UpdateCheckStatus.Failed, current, errorMessage: ex.Message);
            }
        }

        public static bool IsNewerVersion(string currentVersion, string latestTag)
        {
            if (!TryParseSemVer(currentVersion, out Version? cur, out bool curPre)
                || !TryParseSemVer(latestTag, out Version? latest, out bool latestPre)
                || cur == null || latest == null)
            {
                return false;
            }

            int cmp = latest.CompareTo(cur);
            if (cmp != 0)
            {
                return cmp > 0;
            }
            // Stable release is newer than same-number prerelease
            return curPre && !latestPre;
        }

        public static bool TryParseSemVer(string raw, out Version? version, out bool isPrerelease)
        {
            version = null;
            isPrerelease = false;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(1);
            }

            int dashIdx = s.IndexOf('-');
            if (dashIdx >= 0)
            {
                isPrerelease = true;
                s = s.Substring(0, dashIdx);
            }
            int plusIdx = s.IndexOf('+');
            if (plusIdx >= 0)
            {
                s = s.Substring(0, plusIdx);
            }

            string[] parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 4)
            {
                return false;
            }

            int[] nums = new int[3];
            for (int i = 0; i < Math.Min(3, parts.Length); i++)
            {
                if (!int.TryParse(parts[i], out int val) || val < 0)
                {
                    return false;
                }
                nums[i] = val;
            }

            version = new Version(nums[0], nums[1], nums[2]);
            return true;
        }

        public static string ExtractReleaseHighlights(string? body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return string.Empty;
            }

            var lines = body.Replace("\r\n", "\n").Split('\n');
            var bullets = new List<string>();
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.StartsWith("- ") || line.StartsWith("* "))
                {
                    string clean = line.Substring(2).Replace("**", "").Replace("`", "").Trim();
                    if (clean.Length > 0)
                    {
                        bullets.Add("• " + (clean.Length > 72 ? clean.Substring(0, 69) + "..." : clean));
                        if (bullets.Count >= 3)
                        {
                            break;
                        }
                    }
                }
            }

            return string.Join("\n", bullets);
        }
    }
}
