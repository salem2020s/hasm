using System.Net;
using System.Text;

namespace Hasm.Database.IntegrationTests;

/// <summary>Raw HTTP helper of the LW-M6 report endpoint tests (binary bodies: CSV, XLSX and PDF downloads). Test code only.</summary>
internal static class Lw6Http
{
    internal const string CookieName = "__Host-hasm_session";

    internal sealed record Raw(HttpStatusCode Status, byte[] Body, string? ContentType, string? CacheControl, string? Disposition)
    {
        public string Text => Encoding.UTF8.GetString(Body);
    }

    internal static async Task<Raw> Get(HttpClient client, string path, string? cookie = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) req.Headers.Add("Cookie", $"{CookieName}={cookie}");
        using var resp = await client.SendAsync(req);
        return new Raw(resp.StatusCode, await resp.Content.ReadAsByteArrayAsync(), resp.Content.Headers.ContentType?.MediaType, resp.Headers.CacheControl?.ToString(), resp.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
    }

    /// <summary>The CSV lines (BOM removed, empty trailing line dropped).</summary>
    internal static List<string[]> CsvRows(Raw r) => [.. r.Text.TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(','))];
}
