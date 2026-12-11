using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Licensing.Contracts;
using Npgsql;
using NpgsqlTypes;

namespace Hasm.Licensing.Service.Core;

public sealed class LicensingException(string code, int status = 400) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

public sealed class LicensingOptions
{
    public string Product { get; set; } = "hasm";
    public TimeSpan ChallengeLifetime { get; set; } = TimeSpan.FromMinutes(5);
    /// <summary>Per source / global activation attempts per window (rate-limit hook defaults; the real limiter sits in front of the service too).</summary>
    public int AttemptsPerSource { get; set; } = 30;
    public int AttemptsGlobal { get; set; } = 3000;
    public TimeSpan RateWindow { get; set; } = TimeSpan.FromMinutes(1);
}

/// <summary>Truncated, non-reversible source key for rate limiting (never a full IP address in the database).</summary>
public sealed record RequestSource(string Key)
{
    public static readonly RequestSource Local = new("local");
}

/// <summary>Rate limiting hook (architecture 6.1, T-6). Returns false when the caller is over the limit.</summary>
public interface IRateLimiter
{
    bool Allow(string scope, string key);
}

public sealed class InMemoryRateLimiter(TimeProvider clock, LicensingOptions options) : IRateLimiter
{
    private readonly Dictionary<string, Queue<DateTimeOffset>> hits = new();
    private readonly object gate = new();

    public bool Allow(string scope, string key)
    {
        var limit = scope.EndsWith("-global", StringComparison.Ordinal) ? options.AttemptsGlobal : options.AttemptsPerSource;
        var now = clock.GetUtcNow();
        lock (gate)
        {
            var k = scope + "|" + key;
            if (!hits.TryGetValue(k, out var q)) hits[k] = q = new();
            while (q.Count > 0 && now - q.Peek() > options.RateWindow) q.Dequeue();
            if (q.Count >= limit) return false;
            q.Enqueue(now);
            return true;
        }
    }
}

public sealed class NoRateLimiter : IRateLimiter { public bool Allow(string scope, string key) => true; }

/// <summary>Secret key of the code HMAC. Production: Key Vault secret (architecture 5.1). Never stored in the database.</summary>
public interface IPepperProvider { byte[] GetPepper(); }
public sealed class StaticPepperProvider(byte[] pepper) : IPepperProvider
{
    public byte[] GetPepper() => pepper.Length >= 32 ? pepper : throw new InvalidOperationException("The pepper must be at least 32 bytes.");
}

public sealed record Json(string Text);

internal static class Db
{
    public static NpgsqlCommand Cmd(this NpgsqlConnection c, NpgsqlTransaction? t, string sql, params object?[] p)
    {
        var cmd = new NpgsqlCommand(sql, c, t);
        foreach (var v in p)
        {
            var prm = v switch
            {
                Json j => new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = j.Text },
                DateTimeOffset d => new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = d.UtcDateTime },
                DateTime d => new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = DateTime.SpecifyKind(d, DateTimeKind.Utc) },
                null => new NpgsqlParameter { Value = DBNull.Value },
                _ => new NpgsqlParameter { Value = v },
            };
            cmd.Parameters.Add(prm);
        }
        return cmd;
    }

    public static async Task<int> Exec(this NpgsqlConnection c, NpgsqlTransaction? t, string sql, params object?[] p)
    {
        await using var cmd = c.Cmd(t, sql, p);
        return await cmd.ExecuteNonQueryAsync();
    }

    public static async Task<object?> Scalar(this NpgsqlConnection c, NpgsqlTransaction? t, string sql, params object?[] p)
    {
        await using var cmd = c.Cmd(t, sql, p);
        var r = await cmd.ExecuteScalarAsync();
        return r is DBNull ? null : r;
    }
}

/// <summary>Append-only, hash-chained audit (the chain itself is computed by the database under a lock).</summary>
public static class Audit
{
    internal static Task Append(NpgsqlConnection c, NpgsqlTransaction? t, DateTime now, string actor, string action, string target, string detailsJson = "{}") =>
        c.Exec(t, "INSERT INTO audit_log (at, actor, action, target, details) VALUES ($1,$2,$3,$4,$5)", now, actor, action, target, new Json(detailsJson));

    /// <summary>Returns null when the whole chain verifies, otherwise the chain number of the first broken link.</summary>
    public static async Task<long?> FirstBrokenLinkAsync(NpgsqlDataSource db)
    {
        await using var c = await db.OpenConnectionAsync();
        var r = await c.Scalar(null, "SELECT audit_chain_first_bad()");
        return r is long l ? l : null;
    }
}

/// <summary>Draft schema loader of the SERVICE database: ordered embedded SQL, contiguous numbers, content hashes recorded and re-checked, DROP refused (forward-only).</summary>
public static class ServiceSchema
{
    private static readonly Regex Drop = new(@"(?im)^\s*DROP\s", RegexOptions.Compiled);

    public static IReadOnlyList<(int Number, string Name, string Sql)> Load()
    {
        var asm = typeof(ServiceSchema).Assembly;
        var list = new List<(int, string, string)>();
        foreach (var res in asm.GetManifestResourceNames().Where(n => n.Contains(".Schema.") && n.EndsWith(".sql", StringComparison.Ordinal)))
        {
            var file = res[(res.IndexOf(".Schema.", StringComparison.Ordinal) + 8)..];
            var m = Regex.Match(file, @"^(\d{4})_[a-z0-9_]+\.sql$");
            if (!m.Success) throw new InvalidOperationException($"Unexpected schema resource name {file}.");
            using var s = asm.GetManifestResourceStream(res)!;
            using var r = new StreamReader(s, Encoding.UTF8);
            var sql = r.ReadToEnd();
            if (Drop.IsMatch(sql)) throw new InvalidOperationException($"Migration {file} contains DROP; the loader is forward-only.");
            list.Add((int.Parse(m.Groups[1].Value), file, sql));
        }
        list.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        for (var i = 0; i < list.Count; i++)
            if (list[i].Item1 != i + 1) throw new InvalidOperationException("Service migrations must be contiguous from 0001.");
        return list;
    }

    public static async Task ApplyAsync(NpgsqlDataSource db)
    {
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        await c.Exec(tx, "SELECT pg_advisory_xact_lock(7449123002)");
        await c.Exec(tx, "CREATE TABLE IF NOT EXISTS schema_migration (number integer PRIMARY KEY, name text NOT NULL, sha256 bytea NOT NULL, applied_at timestamptz NOT NULL DEFAULT now())");
        foreach (var (number, name, sql) in Load())
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sql));
            var existing = await c.Scalar(tx, "SELECT sha256 FROM schema_migration WHERE number = $1", number);
            if (existing is byte[] h)
            {
                if (!h.AsSpan().SequenceEqual(hash)) throw new InvalidOperationException($"Applied migration {name} was changed after it was applied.");
                continue;
            }
            await c.Exec(tx, sql);
            await c.Exec(tx, "INSERT INTO schema_migration (number, name, sha256) VALUES ($1,$2,$3)", number, name, hash);
        }
        await tx.CommitAsync();
    }

    /// <summary>Least-privilege runtime grants (no DELETE anywhere; audit and entitlement history INSERT/SELECT only).</summary>
    public static async Task GrantRuntimeAsync(NpgsqlDataSource db, string role)
    {
        if (!Regex.IsMatch(role, "^[a-z][a-z0-9_]{0,40}$")) throw new ArgumentException("Invalid role name.");
        await using var c = await db.OpenConnectionAsync();
        foreach (var t in new[] { "licence", "activation_code", "activation", "challenge", "request_log", "signing_key", "transfer_case" })
            await c.Exec(null, $"GRANT SELECT, INSERT, UPDATE ON {t} TO {role}");
        foreach (var t in new[] { "entitlement_issue", "abuse_signal", "audit_log" })
            await c.Exec(null, $"GRANT SELECT, INSERT ON {t} TO {role}");
        await c.Exec(null, $"GRANT USAGE ON SEQUENCE abuse_signal_id_seq TO {role}");
        await c.Exec(null, $"GRANT SELECT ON schema_migration TO {role}");
    }
}
