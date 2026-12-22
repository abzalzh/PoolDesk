using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

// Serialize metadata requests, including simultaneous opens from different pages.
internal static class CollectorCache
{
    static readonly SemaphoreSlim gate = new(1,1);
    static readonly Dictionary<string,(long until,string json)> entries = new();
    static long next;
    internal static async Task<JsonDocument> Get(HttpClient client, string url, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            long now = Environment.TickCount64;
            foreach (var key in entries.Where(p => p.Value.until <= now).Select(p=>p.Key).ToArray()) entries.Remove(key);
            if (entries.TryGetValue(url, out var cached)) return JsonDocument.Parse(cached.json);
            if (next > now) await Task.Delay((int)(next-now),token).ConfigureAwait(false);
            next = Environment.TickCount64 + 600;
            var doc = await InputPolicy.Json(client,url,token).ConfigureAwait(false);
            var json = doc.RootElement.GetRawText();
            if (entries.Count >= 12 || entries.Values.Sum(e=>e.json.Length) + json.Length > InputPolicy.JsonLimit) entries.Clear();
            entries[url] = (Environment.TickCount64+20000,json);
            return doc;
        }
        catch (OperationCanceledException ex) when (!token.IsCancellationRequested)
        {
            throw new IOException(UiText.Pick("osu!Collector не ответил вовремя. Повтори запрос.", "osu!Collector timed out. Try again."), ex);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
        {
            next = Environment.TickCount64 + 30000;
            throw;
        }
        finally { gate.Release(); }
    }
}

internal static class MirrorHealth
{
    static readonly SemaphoreSlim gate = new(1,1);
    static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(7) };
    static Dictionary<string,long?> results = new();
    static long expires;
    internal static async Task<long?> Check(HttpClient http, string endpoint, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            var watch = Stopwatch.StartNew();
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint + "52203");
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0,3);
            request.Headers.UserAgent.ParseAdd("PoolDesk/" + BuildInfo.Version);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            using var stream = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
            byte[] data = new byte[4];
            await stream.ReadExactlyAsync(data,limit.Token).ConfigureAwait(false);
            return data.AsSpan().SequenceEqual("PK\x03\x04"u8) ? watch.ElapsedMilliseconds : null;
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is IOException or HttpRequestException or OperationCanceledException)
        { return null; }
    }
    internal static async Task<Dictionary<string,long?>> Measure(CancellationToken token, bool force = false)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (Environment.TickCount64 < expires - (force ? 280000 : 0)) return results;
            var data = await Task.WhenAll(DownloadQueue.Mirrors.Select(async p =>
                (p.Key, elapsed:await Check(client,p.Value,token).ConfigureAwait(false)))).ConfigureAwait(false);
            results = data.ToDictionary(x=>x.Key,x=>x.elapsed);
            expires = Environment.TickCount64 + 300000;
            return results;
        }
        finally { gate.Release(); }
    }
    internal static IEnumerable<string> Order(List<string> manual, Dictionary<string,long?> values) =>
        manual.OrderBy(key => values.GetValueOrDefault(key) ?? long.MaxValue);
}
