using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Normalised, comparable description of a database for the template equivalence checks (docs/CI-DESIGN-PG-TEMPLATE-DATABASE.md sections 4.4 and 12): the CATALOG (relations, columns, constraints, indexes, sequence
/// definitions without last values, functions, triggers with their enabled state, event triggers, views, rules, policies, comments, ACLs, types, extensions, schemas) and the SEED ROWS of every table, minus the registered
/// per-database generated values. All connections are non-pooled. Nothing here reads a template: callers pass a raw clone or a provisioned database.
/// </summary>
internal static class PgCatalogDigest
{
    private const string UserNamespace = "n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg\\_toast%' AND n.nspname NOT LIKE 'pg\\_temp%'";

    /// <summary>
    /// THE register of per-database generated values (design section 9): every table that holds rows after the migrations, with the columns of its rows that are generated per database (a random key, or a timestamp of the
    /// build time) and are therefore left out of the row digest. A table with rows that is not in this register fails the build verification and the canary; so does a seeded table with a column whose catalog default is
    /// generated (random or time based) and that is not registered here. Adding a seed or a generated default forces a conscious decision here, before the migration can merge.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> SeedRegister(TemplateKind kind) => kind == TemplateKind.Company ? CompanySeedRegister : SystemSeedRegister;

    private static readonly Dictionary<string, string[]> CompanySeedRegister = new()
    {
        ["migration_journal"] = ["applied_at"],
        ["t_8ba6c27d"] = ["c_358158d2", "c_fd99167e", "c_2e3703ee"],     // the main branch: its generated key (0004:18) and created/updated (build time)
        ["t_c9407ec9"] = ["c_f21fea85"],                                  // the two flow-mode anchors: created-at (0048:23)
        ["t_451e91be"] = [],                                              // currency reference (0003:73), constants
        ["t_b265f640"] = [],                                              // tracking ledger settings (0056:31), constants
        ["t_7aebcbd4"] = [],                                              // tracking settings (0060:19), constants
    };

    private static readonly Dictionary<string, string[]> SystemSeedRegister = new()
    {
        ["migration_journal"] = ["applied_at"],
        ["t_359332ac"] = ["c_9f7e535b", "c_1dd9dad5"],                     // preset roles: fixed ids; created/updated are now() of the build (0004:109-112 and the later preset migrations)
        ["t_3e3d4119"] = [],                                              // role permissions (fixed ids)
    };

    private static readonly Regex GeneratedDefault = new(@"gen_random_uuid|uuid_generate|now\(\)|clock_timestamp|statement_timestamp|transaction_timestamp|current_timestamp|nextval|random\(\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static string NonPooled(string cs) => new NpgsqlConnectionStringBuilder(cs) { Pooling = false }.ConnectionString;

    private static async Task<NpgsqlConnection> OpenAsync(string cs)
    {
        var c = new NpgsqlConnection(NonPooled(cs));
        await c.OpenAsync();
        return c;
    }

    private static async Task<List<string>> LinesAsync(NpgsqlConnection conn, string sql)
    {
        var l = new List<string>();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) l.Add(r.GetString(0));
        return l;
    }

    /// <summary>The catalog as sorted, human readable lines (function bodies and view definitions as MD5 so a line stays short; the first differing line names the object).</summary>
    public static async Task<IReadOnlyList<string>> CatalogAsync(string connectionString)
    {
        await using var conn = await OpenAsync(connectionString);
        var lines = new List<string>();
        string[] queries =
        [
            $"SELECT concat_ws('|','schema',n.nspname,coalesce(n.nspacl::text,''),pg_get_userbyid(n.nspowner)) FROM pg_namespace n WHERE {UserNamespace} OR n.nspname = 'public'",
            $"SELECT concat_ws('|','rel',n.nspname||'.'||c.relname,c.relkind::text,pg_get_userbyid(c.relowner),coalesce(c.relacl::text,''),c.relpersistence::text,c.relrowsecurity,c.relforcerowsecurity,coalesce(c.reloptions::text,'')) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind IN ('r','p','v','m','S','f','i','I') AND {UserNamespace}",
            $"SELECT concat_ws('|','col',n.nspname||'.'||c.relname,a.attnum,a.attname,format_type(a.atttypid,a.atttypmod),a.attnotnull,coalesce(pg_get_expr(d.adbin,d.adrelid),''),a.attidentity::text,a.attgenerated::text,coalesce(a.attacl::text,'')) FROM pg_attribute a JOIN pg_class c ON c.oid=a.attrelid JOIN pg_namespace n ON n.oid=c.relnamespace LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum WHERE a.attnum>0 AND NOT a.attisdropped AND c.relkind IN ('r','p','v','m','f') AND {UserNamespace}",
            $"SELECT concat_ws('|','con',coalesce(c.conrelid::regclass::text, c.contypid::regtype::text),c.conname,c.contype::text,pg_get_constraintdef(c.oid),c.condeferrable,c.condeferred,c.convalidated) FROM pg_constraint c JOIN pg_namespace n ON n.oid=c.connamespace WHERE {UserNamespace}",
            "SELECT concat_ws('|','idx',i.schemaname,i.tablename,i.indexname,i.indexdef) FROM pg_indexes i WHERE i.schemaname NOT IN ('pg_catalog','information_schema')",
            "SELECT concat_ws('|','idxstate',c.relname,x.indisvalid,x.indisready,x.indisunique,x.indisprimary) FROM pg_index x JOIN pg_class c ON c.oid=x.indexrelid JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg\\_toast%'",
            "SELECT concat_ws('|','seq',schemaname||'.'||sequencename,data_type::text,start_value,min_value,max_value,increment_by,cycle,cache_size) FROM pg_sequences WHERE schemaname NOT IN ('pg_catalog','information_schema')",
            $"SELECT concat_ws('|','fn',n.nspname||'.'||p.proname||'('||pg_get_function_identity_arguments(p.oid)||')',p.prokind::text,md5(pg_get_functiondef(p.oid)),coalesce(p.proacl::text,''),pg_get_userbyid(p.proowner),p.prosecdef,coalesce(p.proconfig::text,'')) FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE p.prokind IN ('f','p') AND {UserNamespace}",
            "SELECT concat_ws('|','trg',t.tgrelid::regclass::text,t.tgname,t.tgenabled::text,md5(pg_get_triggerdef(t.oid))) FROM pg_trigger t WHERE NOT t.tgisinternal",
            "SELECT concat_ws('|','evt',e.evtname,e.evtevent,e.evtfoid::regproc::text,e.evtenabled::text,coalesce(e.evttags::text,'')) FROM pg_event_trigger e",
            $"SELECT concat_ws('|','view',n.nspname||'.'||c.relname,md5(pg_get_viewdef(c.oid))) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind IN ('v','m') AND {UserNamespace}",
            "SELECT concat_ws('|','rule',schemaname||'.'||tablename,rulename,md5(definition)) FROM pg_rules WHERE schemaname NOT IN ('pg_catalog','information_schema')",
            "SELECT concat_ws('|','pol',schemaname||'.'||tablename,policyname,permissive,roles::text,cmd,coalesce(qual,''),coalesce(with_check,'')) FROM pg_policies",
            "SELECT concat_ws('|','cmt',pg_describe_object(d.classoid,d.objoid,d.objsubid),d.description) FROM pg_description d WHERE d.objoid >= 16384 AND d.classoid <> 'pg_database'::regclass",
            "SELECT concat_ws('|','ext',extname,extversion) FROM pg_extension",
            $"SELECT concat_ws('|','type',n.nspname||'.'||t.typname,t.typtype::text,coalesce(format_type(t.typbasetype,t.typtypmod),''),t.typnotnull,coalesce(t.typdefault,''),coalesce((SELECT string_agg(e.enumlabel, ',' ORDER BY e.enumsortorder) FROM pg_enum e WHERE e.enumtypid=t.oid),'')) FROM pg_type t JOIN pg_namespace n ON n.oid=t.typnamespace WHERE t.typtype IN ('e','d') AND {UserNamespace}",
            "SELECT concat_ws('|','defacl',pg_get_userbyid(d.defaclrole),d.defaclobjtype::text,d.defaclacl::text) FROM pg_default_acl d",
        ];
        foreach (var q in queries) lines.AddRange(await LinesAsync(conn, q));
        lines.Sort(StringComparer.Ordinal);
        return lines;
    }

    /// <summary>The row digest of every user table that holds rows: table -> (row count, MD5 of the sorted rows minus the registered generated columns). Tables without rows are not listed.</summary>
    public static async Task<IReadOnlyDictionary<string, (long Rows, string Digest)>> SeedRowsAsync(TemplateKind kind, string connectionString, params string[] ignoreTables)
    {
        await using var conn = await OpenAsync(connectionString);
        var register = SeedRegister(kind);
        var tables = await LinesAsync(conn,
            "SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind IN ('r','p') AND n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg\\_toast%' ORDER BY 1");
        var result = new SortedDictionary<string, (long, string)>(StringComparer.Ordinal);
        foreach (var t in tables)
        {
            var quoted = new NpgsqlCommandBuilder().QuoteIdentifier(t);
            long count;
            await using (var c = new NpgsqlCommand($"SELECT count(*) FROM {quoted}", conn)) count = (long)(await c.ExecuteScalarAsync())!;
            if (count == 0 || ignoreTables.Contains(t)) continue;
            var excluded = register.TryGetValue(t, out var cols) ? cols : [];
            await using var cmd = new NpgsqlCommand(
                $"SELECT md5(coalesce(string_agg(r, E'\\n' ORDER BY r), '')) FROM (SELECT (to_jsonb(x) - @ex::text[])::text AS r FROM {quoted} x) s", conn);
            cmd.Parameters.AddWithValue("ex", excluded);
            result[t] = (count, (string)(await cmd.ExecuteScalarAsync())!);
        }
        return result;
    }

    /// <summary>Problems with the generated-value register: a table with rows that is not registered, a registered column that does not exist, and a seeded table with a generated-style default that is not registered.</summary>
    public static async Task<IReadOnlyList<string>> RegisterProblemsAsync(TemplateKind kind, string connectionString, params string[] ignoreTables)
    {
        var problems = new List<string>();
        var register = SeedRegister(kind);
        var rows = await SeedRowsAsync(kind, connectionString, ignoreTables);
        foreach (var t in rows.Keys.Where(t => !register.ContainsKey(t)))
            problems.Add($"table {t} holds {rows[t].Rows} row(s) after the migrations but is not on the seed register (a new seed: decide how its per-database values are handled)");
        await using var conn = await OpenAsync(connectionString);
        foreach (var (table, columns) in register)
        {
            if (!rows.ContainsKey(table)) { problems.Add($"registered seed table {table} holds no rows"); continue; }
            var existing = await LinesAsync(conn, $"SELECT concat_ws('|', a.attname::text, coalesce(pg_get_expr(d.adbin,d.adrelid),'')) FROM pg_attribute a JOIN pg_class c ON c.oid=a.attrelid LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum WHERE c.relname='{table}' AND a.attnum>0 AND NOT a.attisdropped");
            var names = existing.Select(l => l.Split('|')[0]).ToHashSet(StringComparer.Ordinal);
            foreach (var col in columns.Where(c => !names.Contains(c))) problems.Add($"registered column {table}.{col} does not exist");
            foreach (var l in existing)
            {
                var parts = l.Split('|', 2);
                if (GeneratedDefault.IsMatch(parts[1]) && !columns.Contains(parts[0]))
                    problems.Add($"seeded table {table} has a generated default on column {parts[0]} ({parts[1]}) that is not on the register");
            }
        }
        return problems;
    }

    /// <summary>The first difference in catalog or seed digests between two databases of the same kind, or null when they are equal.</summary>
    public static async Task<string?> DifferenceAsync(TemplateKind kind, string connectionA, string connectionB, params string[] ignoreTables)
    {
        var a = await CatalogAsync(connectionA); var b = await CatalogAsync(connectionB);
        var onlyA = a.Except(b, StringComparer.Ordinal).Take(3).ToList(); var onlyB = b.Except(a, StringComparer.Ordinal).Take(3).ToList();
        if (onlyA.Count > 0 || onlyB.Count > 0) return $"catalog differs (only in the clone: [{string.Join("; ", onlyA)}]; only in the fully provisioned database: [{string.Join("; ", onlyB)}])";
        var sa = await SeedRowsAsync(kind, connectionA, ignoreTables); var sb = await SeedRowsAsync(kind, connectionB, ignoreTables);
        foreach (var t in sa.Keys.Union(sb.Keys).Order(StringComparer.Ordinal))
            if (!sa.TryGetValue(t, out var x) || !sb.TryGetValue(t, out var y) || x != y) return $"seed rows of table {t} differ ({(sa.TryGetValue(t, out x) ? x.Rows : 0)} vs {(sb.TryGetValue(t, out y) ? y.Rows : 0)} rows or content)";
        var problems = await RegisterProblemsAsync(kind, connectionA, ignoreTables);
        return problems.Count == 0 ? null : "register: " + problems[0];
    }

    public static string Sha(IEnumerable<string> lines) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines)))).ToLowerInvariant();
}
