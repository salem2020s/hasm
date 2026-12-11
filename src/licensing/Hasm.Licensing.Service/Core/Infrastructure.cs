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
    public string Product { get; set; } = "HASM";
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
    /// <summary>Upper bound of tracked buckets: beyond it expired buckets are dropped, and if the table is still full every NEW key shares one overflow bucket (a flood cannot grow memory and cannot reset another key's counter).</summary>
    public const int MaxBuckets = 10_000;
    private readonly Dictionary<string, Queue<DateTimeOffset>> hits = new();
    private readonly object gate = new();
    internal int BucketCount { get { lock (gate) return hits.Count; } }

    public bool Allow(string scope, string key)
    {
        var limit = scope.EndsWith("-global", StringComparison.Ordinal) ? options.AttemptsGlobal : options.AttemptsPerSource;
        var now = clock.GetUtcNow();
        lock (gate)
        {
            var k = scope + "|" + key;
            if (!hits.TryGetValue(k, out var q))
            {
                if (hits.Count >= MaxBuckets)
                {
                    foreach (var dead in hits.Where(h => h.Value.Count == 0 || now - h.Value.Peek() > options.RateWindow).Select(h => h.Key).ToList()) hits.Remove(dead);
                    if (hits.Count >= MaxBuckets) k = scope + "|*overflow*";
                }
                if (!hits.TryGetValue(k, out q)) hits[k] = q = new();
            }
            while (q.Count > 0 && now - q.Peek() > options.RateWindow) q.Dequeue();
            if (q.Count >= limit) return false;
            q.Enqueue(now);
            return true;
        }
    }
}

public sealed class NoRateLimiter : IRateLimiter { public bool Allow(string scope, string key) => true; }

/// <summary>
/// Secret keys of the code HMAC (production: Key Vault secrets, architecture 5.1; never stored in the database). Each pepper has an id stored with the code, so a pepper can be rotated:
/// new codes use <see cref="CurrentId"/>, codes of every other id in <see cref="Ids"/> are still found until that pepper is retired.
/// </summary>
public interface IPepperProvider
{
    string CurrentId { get; }
    IReadOnlyList<string> Ids { get; }
    byte[] Get(string id);
}

public sealed class StaticPepperProvider : IPepperProvider
{
    private readonly Dictionary<string, byte[]> peppers;
    public StaticPepperProvider(byte[] pepper, string id = "p1") : this(id, new Dictionary<string, byte[]> { [id] = pepper }) { }
    public StaticPepperProvider(string currentId, IReadOnlyDictionary<string, byte[]> peppers)
    {
        if (!peppers.ContainsKey(currentId) || peppers.Any(p => p.Value.Length < 32 || !System.Text.RegularExpressions.Regex.IsMatch(p.Key, "^[A-Za-z0-9_-]{1,32}$"))) throw new InvalidOperationException("Every pepper must be at least 32 bytes with a valid id and the current id must exist.");
        CurrentId = currentId; this.peppers = new(peppers);
    }
    public string CurrentId { get; }
    public IReadOnlyList<string> Ids => peppers.Keys.ToList();
    public byte[] Get(string id) => peppers[id];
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

    /// <summary>Audit rows of one transaction, written as the LAST statements before commit: the global audit lock (the hash chain) must never be held across a signer round trip or other slow work.</summary>
    internal sealed class Pending
    {
        private readonly List<(string Actor, string Action, string Target, string Details)> rows = [];
        public void Add(string actor, string action, string target, string details = "{}") => rows.Add((actor, action, target, details));
        public async Task FlushAsync(NpgsqlConnection c, NpgsqlTransaction t, DateTime now) { foreach (var r in rows) await Append(c, t, now, r.Actor, r.Action, r.Target, r.Details); rows.Clear(); }
    }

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
    private static readonly Regex Drop = new(@"\bDROP\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    /// <summary>
    /// True when the SQL contains the word DROP in CODE: anywhere outside comments (line, nested block) and outside plain single-quoted string literals; dollar-quoted bodies (function bodies) and quoted identifiers count as code.
    /// A literal such as <c>'--'</c> therefore cannot hide a following DROP, and a comment cannot hide one either. Forward-only: also catches ALTER ... DROP COLUMN/CONSTRAINT.
    /// </summary>
    internal static bool ContainsDrop(string sql) => Drop.IsMatch(StripCommentsAndLiterals(sql));

    internal static string StripCommentsAndLiterals(string sql)
    {
        var o = new StringBuilder(sql.Length);
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-') { while (i < sql.Length && sql[i] != '\n') i++; o.Append(' '); continue; }
            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                var depth = 1; i += 2;
                while (i < sql.Length && depth > 0)
                {
                    if (sql[i] == '/' && i + 1 < sql.Length && sql[i + 1] == '*') { depth++; i += 2; }
                    else if (sql[i] == '*' && i + 1 < sql.Length && sql[i + 1] == '/') { depth--; i += 2; }
                    else i++;
                }
                o.Append(' '); continue;
            }
            if (c == '\'')
            {
                i++;
                while (i < sql.Length) { if (sql[i] == '\'') { if (i + 1 < sql.Length && sql[i + 1] == '\'') { i += 2; continue; } break; } i++; }
                i++; o.Append("''"); continue;
            }
            o.Append(c); i++;
        }
        return o.ToString();
    }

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
            if (ContainsDrop(sql)) throw new InvalidOperationException($"Migration {file} contains DROP; the loader is forward-only.");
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

    /// <summary>
    /// RUNTIME role of the public activation API: column-level grants only. It can run the activation protocol (slot and code-use counters, activations, challenges, idempotency log, entitlement history, audit append) but can NOT create or
    /// change licences or limits, touch signing keys, approve or reject transfer cases, or change code state. No DELETE anywhere; audit and entitlement history INSERT/SELECT only.
    /// </summary>
    public static async Task GrantRuntimeAsync(NpgsqlDataSource db, string role)
    {
        CheckRole(role);
        await using var c = await db.OpenConnectionAsync();
        foreach (var sql in new[]
        {
            $"GRANT SELECT ON licence, activation_code, signing_key, transfer_case, schema_migration TO {role}",
            $"GRANT UPDATE (active_count) ON licence TO {role}",
            $"GRANT UPDATE (use_count) ON activation_code TO {role}",
            $"GRANT SELECT, INSERT ON activation, challenge, request_log TO {role}",
            $"GRANT UPDATE (last_seen, build_version, serial_counter, state, state_changed_at) ON activation TO {role}",
            $"GRANT UPDATE (consumed_at) ON challenge TO {role}",
            $"GRANT UPDATE (response) ON request_log TO {role}",
            $"GRANT UPDATE (state, resolved_at) ON transfer_case TO {role}",
            $"GRANT SELECT, INSERT ON entitlement_issue, abuse_signal, audit_log TO {role}",
            $"GRANT USAGE ON SEQUENCE abuse_signal_id_seq TO {role}",
        }) await c.Exec(null, sql);
    }

    /// <summary>ADMIN role of the (future) admin API and operators: licence, code, key and transfer-case management. Still no DELETE, audit INSERT/SELECT only. Separate principal from the runtime role.</summary>
    public static async Task GrantAdminAsync(NpgsqlDataSource db, string role)
    {
        CheckRole(role);
        await using var c = await db.OpenConnectionAsync();
        foreach (var sql in new[]
        {
            $"GRANT SELECT, INSERT, UPDATE ON licence, activation_code, signing_key, transfer_case TO {role}",
            $"GRANT SELECT ON activation, entitlement_issue, abuse_signal, challenge, request_log, schema_migration TO {role}",
            $"GRANT UPDATE (state, state_changed_at) ON activation TO {role}",
            $"GRANT SELECT, INSERT ON audit_log TO {role}",
        }) await c.Exec(null, sql);
    }

    private static void CheckRole(string role) { if (!Regex.IsMatch(role, "^[a-z][a-z0-9_]{0,40}$")) throw new ArgumentException("Invalid role name."); }
}
