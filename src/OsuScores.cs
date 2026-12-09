using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

// Public read-only OAuth. The operator supplies their own application credentials for this session.
internal sealed class OsuScores : IDisposable
{
    readonly HttpClient http;
    readonly Dictionary<string, (DateTimeOffset Time, JsonElement Scores)> cache = new();
    DateTimeOffset expires, cooldown;
    internal bool Connected => http.DefaultRequestHeaders.Authorization != null && DateTimeOffset.UtcNow < expires;
    internal OsuScores(HttpMessageHandler handler = null)
    {
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.Add("x-api-version", "20220705"); http.DefaultRequestHeaders.UserAgent.ParseAdd("PoolDesk/" + BuildInfo.Version);
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }
    internal async Task Connect(string id, string secret)
    {
        if (!int.TryParse(id, out var n) || n <= 0 || string.IsNullOrWhiteSpace(secret)) throw new InvalidDataException("Invalid OAuth application credentials.");
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://osu.ppy.sh/oauth/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>{
            {"grant_type","client_credentials"},{"client_id",id},{"client_secret",secret},{"scope","public"}})
        };
        using var r = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
        using var json = await Read(r, 16384);
        var root = json.RootElement; var token = root.GetProperty("access_token").GetString();
        if (string.IsNullOrEmpty(token) || !string.Equals(root.GetProperty("token_type").GetString(), "Bearer", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid OAuth response.");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        expires = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(root.GetProperty("expires_in").GetInt32() - 30, 0, 86400)); cache.Clear();
    }
    async Task<JsonDocument> Read(HttpResponseMessage response, int limit)
    {
        if (response.StatusCode == (HttpStatusCode)429)
        {
            cooldown = response.Headers.RetryAfter?.Date ?? DateTimeOffset.UtcNow + (response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1));
            throw new IOException(UiText.Pick("Лимит API. Повтори после ", "API rate limit. Retry after ") + cooldown.LocalDateTime.ToString("t"));
        }
        if (response.StatusCode == HttpStatusCode.Unauthorized) { http.DefaultRequestHeaders.Authorization = null; throw new IOException("osu! API · 401"); }
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > limit || response.Content.Headers.ContentType?.MediaType != "application/json") throw new InvalidDataException("Invalid osu! API response.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20)); using var input = await response.Content.ReadAsStreamAsync(deadline.Token);
        using var buffer = new MemoryStream(); byte[] block = new byte[16384]; int n;
        while ((n = await input.ReadAsync(block, deadline.Token)) > 0) { if (buffer.Length + n > limit) throw new InvalidDataException("osu! API response too large."); buffer.Write(block, 0, n); }
        buffer.Position = 0; return JsonDocument.Parse(buffer, new JsonDocumentOptions { MaxDepth = 32 });
    }
    internal async Task<JsonElement> Recent(long userId)
    {
        if (userId <= 0) throw new ArgumentOutOfRangeException(nameof(userId));
        if (!Connected) throw new IOException(UiText.Pick("Подключи osu! API для текущего сеанса.", "Connect osu! API for this session."));
        string key = userId.ToString(CultureInfo.InvariantCulture);
        if (cache.TryGetValue(key, out var saved) && saved.Time.AddMinutes(2) > DateTimeOffset.UtcNow) return saved.Scores;
        if (DateTimeOffset.UtcNow < cooldown) throw new IOException("Rate limit · " + cooldown.LocalDateTime.ToString("t"));
        using var r = await http.GetAsync("https://osu.ppy.sh/api/v2/users/" + key + "/scores/recent?mode=osu&include_fails=0&limit=100", HttpCompletionOption.ResponseHeadersRead);
        using var doc = await Read(r, 4 * 1024 * 1024); var scores = doc.RootElement.Clone();
        if (scores.ValueKind != JsonValueKind.Array || scores.GetArrayLength() > 100) throw new InvalidDataException("Invalid recent scores.");
        if (cache.Count >= 32) cache.Remove(cache.MinBy(p => p.Value.Time).Key); cache[key] = (DateTimeOffset.UtcNow, scores); return scores;
    }
    internal static List<Attempt> Match(JsonElement recent, PracticeSlot slot, TeamMember member, long osuId)
    {
        var result = new List<Attempt>();
        foreach (var item in recent.EnumerateArray())
        {
            if (item.GetProperty("user_id").GetInt64() != osuId || item.GetProperty("ruleset_id").GetInt32() != 0 || !item.GetProperty("passed").GetBoolean() ||
                !item.TryGetProperty("beatmap", out var map) || map.ValueKind != JsonValueKind.Object || map.GetProperty("id").GetInt32() != slot.MapId) continue;
            var mods = item.GetProperty("mods").EnumerateArray().Select(m =>
            {
                string acronym = m.GetProperty("acronym").GetString();
                if (m.TryGetProperty("settings", out var config) && config.ValueKind == JsonValueKind.Object && config.EnumerateObject().Any()) acronym += " " + config.GetRawText();
                return acronym;
            }).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            bool legacy = item.TryGetProperty("legacy_total_score", out var value) && value.ValueKind == JsonValueKind.Number && value.GetInt64() > 0;
            var stats = item.GetProperty("statistics");
            result.Add(new Attempt
            {
                SlotId = slot.Id,
                PlayerId = member.Id,
                Origin = "osu! API",
                ExternalId = item.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture),
                RetrievedAt = DateTimeOffset.UtcNow,
                Time = item.GetProperty("ended_at").GetDateTimeOffset(),
                Ruleset = "osu",
                Scoring = legacy ? "Stable ScoreV1" : "osu!lazer",
                Score = legacy ? value.GetInt64() : item.GetProperty("total_score").GetInt64(),
                Accuracy = 100 * item.GetProperty("accuracy").GetDecimal(),
                Combo = item.GetProperty("max_combo").GetInt32(),
                Misses = stats.TryGetProperty("miss", out var miss) ? miss.GetInt32() : 0,
                Mods = mods.Length == 0 ? "NM" : string.Join("", mods)
            });
        }
        return result;
    }
    public void Dispose() { http.Dispose(); cache.Clear(); }
}
