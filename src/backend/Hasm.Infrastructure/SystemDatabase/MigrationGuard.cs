using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.SystemDatabase;

/// <summary>
/// One owner-approved replacement of a function that an EARLIER migration created. The entry is bound to the exact content of the
/// replacing migration (its checksum), so an edited or different migration can never reuse it.
/// </summary>
public sealed record GuardFunctionReplacement(string Migration, string Checksum, string Function, string Justification);

/// <summary>
/// One owner-approved removal of NOT NULL from ONE column (the statement "ALTER TABLE t ALTER COLUMN c DROP NOT NULL", nothing else of DROP exists as an allowed form). The entry is bound to the exact content of the
/// migration (its checksum), the table and the column, so an edited migration, another column or another table can never reuse it. Owner decision D-485 (OQ-7 option (a)).
/// </summary>
public sealed record GuardNotNullDrop(MigrationSet Set, int Version, string Migration, string Checksum, string Table, string Column, string Justification);

/// <summary>
/// The migration guard (owner decision 2026-11-21, Q5 of docs/PHASE-3.8D-RESUME-REVIEW.md; design: docs/MIGRATION-GUARD.md).
/// It refuses, before anything is executed, a migration that could remove or neutralize a database safeguard:
/// destructive statements, unsafe trigger switching, replacement of a function of an earlier migration that is not on the
/// allowlist below, and the statements that would make these rules unreadable or bypass them. It is a static text check and
/// therefore deliberately strict: it accepts a small set of canonical forms and refuses everything else that mentions them.
/// </summary>
public static partial class MigrationGuard
{
    // The allowlist (ApprovedFunctionReplacements) is the other part of this class: MigrationSafety/ApprovedFunctionReplacements.cs.
    // It lives outside SystemDatabase/ and CompanyDatabase/ because the schema generators (tools/schema) scan those two folders for
    // physical names that are already taken, and the allowlist has to spell the names of the functions it authorises.

    /// <summary>What one migration does that matters across migrations; <see cref="Violation"/> is null when the script itself is acceptable.</summary>
    internal sealed record Analysis(string? Violation, IReadOnlySet<string> CreatedFunctions, IReadOnlySet<string> ReplacedFunctions, IReadOnlyList<string> SwitchedTriggers, IReadOnlyList<(string Table, string Column)>? DroppedNotNull = null);

    private static readonly ConcurrentDictionary<string, Analysis> Cache = new(StringComparer.Ordinal);

    private const string Ident = @"(?:""(?:[^""]|"""")+""|[A-Za-z_][A-Za-z0-9_$]*)";
    private const string QualifiedIdent = Ident + @"(?:\s*\.\s*" + Ident + ")?";

    [GeneratedRegex(@"--[^\n]*", RegexOptions.CultureInvariant)]
    private static partial Regex LegacyLineComment();

    // "BEFORE TRUNCATE" is the append-only guard trigger (protective); every other TRUNCATE statement stays forbidden.
    [GeneratedRegex(@"\bDROP\b|(?<!\bBEFORE\s+)\bTRUNCATE\b|\bDELETE\s+FROM\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Destructive();

    // The ONLY form of DROP that has an allow path (owner decision D-485, OQ-7 option (a)): the whole top-level statement removing NOT NULL from one named column of one named table.
    // Where it is allowed (exact migration, checksum, table and column) is MigrationSafety/ApprovedNotNullDrops.cs; every other DROP stays refused.
    [GeneratedRegex(@"\bALTER\s+TABLE\s+" + QualifiedIdent + @"\s+ALTER\s+COLUMN\s+" + Ident + @"\s+DROP\s+NOT\s+NULL\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotNullDropText();

    [GeneratedRegex(@"^ALTER\s+TABLE\s+(" + QualifiedIdent + @")\s+ALTER\s+COLUMN\s+(" + Ident + @")\s+DROP\s+NOT\s+NULL$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CanonicalNotNullDrop();

    [GeneratedRegex(@"\bDROP\s+NOT\s+NULL\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AnyNotNullDrop();

    [GeneratedRegex(@"\b(?:DISABLE|ENABLE)\s+(?:(?:REPLICA|ALWAYS)\s+)?(?:TRIGGER|RULE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TriggerSwitch();

    [GeneratedRegex(@"^ALTER\s+TABLE\s+(" + QualifiedIdent + @")\s+(DISABLE|ENABLE)\s+TRIGGER\s+(" + Ident + @")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CanonicalTriggerSwitch();

    [GeneratedRegex(@"\bCREATE\s+(OR\s+REPLACE\s+)?(?:FUNCTION|PROCEDURE)\b(?:\s+(" + QualifiedIdent + @")\s*\()?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateFunction();

    // EXECUTE is accepted in exactly two places: the function of a trigger definition ("EXECUTE FUNCTION|PROCEDURE <name> (") in a
    // top-level CREATE TRIGGER statement, and the EXECUTE privilege ("EXECUTE ON") in a top-level GRANT / REVOKE / ALTER DEFAULT
    // PRIVILEGES statement. Every other EXECUTE (dynamic SQL, PREPARE/EXECUTE, anything inside a body) is refused.
    [GeneratedRegex(@"\bEXECUTE\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AnyExecute();

    [GeneratedRegex(@"\bEXECUTE\s+(?:FUNCTION|PROCEDURE)\s+" + QualifiedIdent + @"\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TriggerExecute();

    [GeneratedRegex(@"\bEXECUTE\s+ON\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrivilegeExecute();

    [GeneratedRegex(@"^CREATE\s+(?:CONSTRAINT\s+)?TRIGGER\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateTriggerStatement();

    [GeneratedRegex(@"^(?:GRANT|REVOKE|ALTER\s+DEFAULT\s+PRIVILEGES)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrivilegeStatement();

    // Every NAME that starts with "pg_" (system catalogs, the pg_catalog and pg_temp schemas, system functions), quoted or not. The bare
    // prefix "pg_" with nothing after it names nothing and is not matched: system migration 0001 uses it in the pattern ('^pg_') that keeps
    // company database names out of the reserved prefix.
    [GeneratedRegex(@"\bpg_\w+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SystemName();

    // pg_advisory_xact_lock must be called with exactly ONE integer literal that is a valid PostgreSQL bigint: the text right after the name is "(", an optional "-", ASCII digits, ")"
    // (whitespace only OUTSIDE the literal, and only the ASCII whitespace of the PostgreSQL scanner: space, tab, newline, CR, FF, VT; .NET \s would also match NBSP, U+3000, U+2028 that PostgreSQL reads as identifier characters). The digits are then parsed with long.TryParse (invariant culture) so the value must lie in -9223372036854775808..9223372036854775807; no "+",
    // no decimal point, exponent, hex, underscore, cast, second argument, nested call, column or parameter. [0-9] (not \d: .NET \d also matches non-ASCII digits).
    [GeneratedRegex(@"\A[ \t\n\r\f\v]*\([ \t\n\r\f\v]*(-?[0-9]+)[ \t\n\r\f\v]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex AdvisoryLockArgument();

    // The same strict call text in the RAW migration text (comments included). Every strict call is blanked (each character becomes a space, line breaks are kept so comment structure is unchanged) and the blanked text is
    // lexed again: a call of the function that is still left (a comment inside the argument list, an unusual whitespace, anything not written as one plain literal) is refused, call by call, no counting.
    [GeneratedRegex(@"\bpg_advisory_xact_lock[ \t\n\r\f\v]*\([ \t\n\r\f\v]*-?[0-9]+[ \t\n\r\f\v]*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AdvisoryLockStrictCallRaw();

    private static bool AdvisoryLockLeftoverAfterBlankingStrictCalls(string sql)
    {
        var blanked = AdvisoryLockStrictCallRaw().Replace(sql, m => string.Concat(m.Value.Select(c => c is '\n' or '\r' ? c : ' ')));
        try { return SystemName().Matches(MigrationSqlLexer.Lex(blanked).Scan).Any(m => m.Value.Equals("pg_advisory_xact_lock", StringComparison.OrdinalIgnoreCase)); }
        catch (MigrationException) { return true; }
    }

    private static bool IsBigintLiteralArgument(string textAfterName) =>
        AdvisoryLockArgument().Match(textAfterName) is { Success: true } m
        && long.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out _);

    /// <summary>
    /// The ONLY "pg_" names a migration may mention, each as an unquoted, unqualified function call "name(". Read-only built-in
    /// functions that the queued migrations need; no catalog relation is ever listed, so no view or statement can be built on one.
    /// Extending this list is a change of the guard (docs/MIGRATION-GUARD.md, "System names").
    /// </summary>
    internal static readonly IReadOnlySet<string> AllowedSystemFunctions = new HashSet<string>(StringComparer.Ordinal)
    {
        "pg_advisory_xact_lock",   // transaction-scoped advisory lock (released at commit or rollback, never session-level): serialises a guard function that has no row to lock (company 0083, migration stage creation against profile version insertion); the _shared, try_ and session-level forms stay refused
        "pg_current_xact_id",   // the id of the current transaction: binds a row to the transaction that wrote it (plan execution, Phase 3.8D)
        "pg_has_role",          // role-membership test in a trigger (planned TOTP guard); reads, never changes
    };

    [GeneratedRegex(@"\b(?:COPY|MERGE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CopyOrMerge();

    [GeneratedRegex(@"\bLANGUAGE\s+(?!(?:sql|plpgsql)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForeignLanguage();

    [GeneratedRegex(@"^(?:BEGIN|START\s+TRANSACTION|COMMIT|ROLLBACK|ABORT|END|SAVEPOINT|RELEASE|PREPARE\s+TRANSACTION)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TransactionControl();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();

    private static readonly (Regex Pattern, string Reason)[] Neutralizers =
    [
        (new(@"\bsession_replication_role\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "changes or mentions session_replication_role (it switches every trigger off)"),
        (new(@"\bstandard_conforming_strings\b|\bbackslash_quote\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "changes or mentions a setting that alters how string literals are read"),
        (new(@"\bALTER\s+(?:FUNCTION|PROCEDURE|ROUTINE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "contains ALTER FUNCTION/PROCEDURE/ROUTINE (rename, move, owner or settings of a function)"),
        (new(@"\bALTER\s+(?:EVENT\s+)?TRIGGER\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "contains ALTER TRIGGER (rename or re-bind of a trigger)"),
        (new(@"\bCREATE\s+OR\s+REPLACE\s+(?:CONSTRAINT\s+)?TRIGGER\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "contains CREATE OR REPLACE TRIGGER (it can re-bind an existing guard trigger; use CREATE TRIGGER)"),
        (new(@"\bCREATE\s+(?:OR\s+REPLACE\s+)?RULE\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "contains CREATE RULE (a rewrite rule can route statements around a guard trigger)"),
        (new(@"\bsearch_path\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "changes or mentions search_path (it decides which function or operator an unqualified name means)"),
        (new(@"\bSECURITY\s+DEFINER\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "contains SECURITY DEFINER (a function that runs with its owner's privileges needs a hardened search_path, which the guard cannot accept yet; see docs/MIGRATION-GUARD.md, \"Known limitation\")"),
        (new(@"\bset_config\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "mentions set_config, quoted or not (a setting changed through a function call cannot be judged by the guard)"),
        (new(@"\b(?:query_to_xml\w*|cursor_to_xml\w*|ts_stat|ts_rewrite)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "mentions a function that runs a query given as text (dynamic SQL without EXECUTE)"),
        (new(@"\bdblink\w*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "mentions dblink (statements sent over another connection cannot be read by the guard)"),
        (new(@"\bCREATE\s+OPERATOR\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "contains CREATE OPERATOR (an operator can shadow a built-in one)"),
        (new(@"\bCREATE\s+EXTENSION\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "contains CREATE EXTENSION (code the guard cannot read)"),
        (new(@"\bBEGIN\s+ATOMIC\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "contains a BEGIN ATOMIC function body (the guard cannot read it; use a dollar-quoted body)"),
    ];

    /// <summary>Throws when the single migration is not acceptable on its own (the rules that need no other migration).</summary>
    public static void EnsureAcceptable(string fileName, string sql)
    {
        var analysis = Analyze(sql);
        if (analysis.Violation is not null) throw new MigrationException($"Migration {fileName} {analysis.Violation}");
        var problem = NotNullDropProblem(ApprovedNotNullDrops, fileName, new MigrationScript(0, fileName, sql).Checksum, analysis);
        if (problem is not null) throw new MigrationException(problem);
    }

    /// <summary>
    /// Throws when a migration of the ordered set replaces a function that an earlier migration of the same set created and the
    /// replacement is not on <see cref="ApprovedFunctionReplacements"/>. Also re-checks every script on its own, so a script that was
    /// not built through <see cref="MigrationScript.Parse"/> is held to the same rules.
    /// </summary>
    public static void EnsureAcceptableSet(IReadOnlyList<MigrationScript> ordered)
    {
        var createdEarlier = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var script in ordered)
        {
            var analysis = Analyze(script.Sql);
            if (analysis.Violation is not null) throw new MigrationException($"Migration {script.Name} {analysis.Violation}");
            EnsureTriggerSwitchesApproved(script, analysis);
            var dropProblem = NotNullDropProblem(ApprovedNotNullDrops, script.Name, script.Checksum, analysis, script.Set, script.Version);
            if (dropProblem is not null) throw new MigrationException(dropProblem);
            foreach (var function in analysis.ReplacedFunctions)
            {
                if (!createdEarlier.TryGetValue(function, out var origin)) continue;
                if (ApprovedFunctionReplacements.Any(a => a.Migration == script.Name && a.Checksum == script.Checksum && a.Function == function)) continue;
                throw new MigrationException(
                    $"Migration {script.Name} replaces function {function}, which migration {origin} created. Replacing a function of an earlier migration is a safeguard change and is " +
                    "refused unless the exact migration and function are on the owner-approved allowlist (MigrationGuard.ApprovedFunctionReplacements; procedure in docs/DEVELOPMENT.md).");
            }
            foreach (var function in analysis.CreatedFunctions) createdEarlier.TryAdd(function, script.Name);
        }
    }

    /// <summary>
    /// Owner decision 2026-11-22 (Q1): a migration may disable and re-enable a trigger ONLY when it is one of the migrations that already
    /// used the pattern when the rule was introduced (<see cref="ApprovedTriggerSwitches"/>), bound to its exact set, number, name,
    /// checksum and the exact triggers it switches. Any other migration with a matched pair is refused, whatever its set or number.
    /// </summary>
    private static void EnsureTriggerSwitchesApproved(MigrationScript script, Analysis analysis)
    {
        var problem = TriggerSwitchProblem(ApprovedTriggerSwitches, script, analysis.SwitchedTriggers);
        if (problem is not null) throw new MigrationException(problem);
    }

    /// <summary>The refusal for a script that removes NOT NULL from a column that is not listed (for exactly this migration name, checksum, table and column) in <paramref name="approved"/>, or null. The list is a parameter so the tests can prove each condition on its own.</summary>
    internal static string? NotNullDropProblem(IReadOnlyList<GuardNotNullDrop> approved, string migration, string checksum, Analysis analysis, MigrationSet? set = null, int? version = null)
    {
        foreach (var (table, column) in analysis.DroppedNotNull ?? [])
        {
            // V-14 L-2: when the set and number are known (EnsureAcceptableSet) the entry must be bound to them as well, like ApprovedTriggerSwitches; the single-script check (EnsureAcceptable, before a set is assigned) keeps name and checksum.
            if (approved.Any(a => a.Migration == migration && a.Checksum == checksum && Key(a.Table) == table && Key(a.Column) == column
                                  && (set is null || a.Set == set) && (version is null || a.Version == version))) continue;
            return $"Migration {migration} (checksum {checksum}) removes NOT NULL from column {Show(column)} of table {Show(table)}. Relaxing a column constraint is a safeguard change and is refused unless the exact migration, checksum, table and column " +
                   "are on the owner-approved allowlist (MigrationGuard.ApprovedNotNullDrops; procedure in docs/DEVELOPMENT.md and docs/MIGRATION-GUARD.md). This migration is refused.";
        }
        return null;
    }

    /// <summary>The refusal for a script that switches triggers and is not covered by <paramref name="approved"/>, or null. The list is a parameter so the tests can prove each condition on its own.</summary>
    internal static string? TriggerSwitchProblem(IReadOnlyList<ApprovedTriggerSwitch> approved, MigrationScript script, IReadOnlyList<string> switched)
    {
        if (switched.Count == 0) return null;
        if (approved.Any(a => a.Set == script.Set && a.Version == script.Version && a.Name == script.Name && a.Checksum == script.Checksum
                              && a.Triggers.Order(StringComparer.Ordinal).SequenceEqual(switched)))
            return null;
        return
            $"Migration {script.Name} (set {script.Set}, number {script.Version:0000}, checksum {script.Checksum}) disables and re-enables trigger(s) {string.Join(", ", switched)}. " +
            "Switching a trigger off inside a migration is frozen to the migrations that already did so when the rule was introduced (owner decision 2026-11-22, Q1): a new use " +
            "needs an explicit owner-approved, independently reviewed entry on MigrationGuard.ApprovedTriggerSwitches, bound to the exact set, number, name and checksum of the migration " +
            "(procedure in docs/DEVELOPMENT.md, \"Migration guard\"). This migration is refused.";
    }

    internal static Analysis Analyze(string sql)
    {
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
        return Cache.GetOrAdd(key, _ => AnalyzeUncached(sql));
    }

    private static Analysis AnalyzeUncached(string sql)
    {
        var none = new HashSet<string>();
        Analysis Refuse(string violation) => new(violation, none, none, []);

        // The original check: every "--" to the end of the line is ignored, everything else is read. The ONLY text taken out first is the statement text "ALTER TABLE t ALTER COLUMN c DROP NOT NULL" (owner decision D-485): every such text must turn out to be
        // a whole top-level statement (counted below), and each of them is then judged against the exact allowlist; any other DROP, also one attached to such a statement (", DROP COLUMN x"), is still found here.
        if (Destructive().IsMatch(NotNullDropText().Replace(LegacyLineComment().Replace(sql, ""), " ")))
            return Refuse("contains a destructive statement (DROP/TRUNCATE/DELETE); not allowed.");

        MigrationSqlLexer.Result lexed;
        try { lexed = MigrationSqlLexer.Lex(sql); }
        catch (MigrationException e) { return Refuse($"cannot be read safely ({e.Message}); not allowed."); }

        // The same check on the accurately read text, so a statement cannot hide behind "--" inside a string literal or a quoted name.
        if (Destructive().IsMatch(NotNullDropText().Replace(lexed.Scan, " ")))
            return Refuse("contains a destructive statement (DROP/TRUNCATE/DELETE); not allowed.");

        foreach (var (pattern, reason) in Neutralizers)
            if (pattern.IsMatch(lexed.Scan)) return Refuse($"{reason}; not allowed.");

        foreach (Match m in SystemName().Matches(lexed.Scan))
        {
            var quoted = m.Index > 0 && lexed.Scan[m.Index - 1] == '"';
            var qualified = lexed.Scan.AsSpan(0, m.Index).TrimEnd().EndsWith(".");
            var called = lexed.Scan.AsSpan(m.Index + m.Length).TrimStart().StartsWith("(");
            if (quoted || qualified || !called || m.Value.Any(c => c > 0x7F) || !AllowedSystemFunctions.Contains(m.Value.ToLowerInvariant()))
                return Refuse($"mentions the system name {m.Value} (every name starting with pg_ is refused, in code and in strings alike, except a plain call of: {string.Join(", ", AllowedSystemFunctions.Order(StringComparer.Ordinal))}); not allowed.");
            if (m.Value.Equals("pg_advisory_xact_lock", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsBigintLiteralArgument(lexed.Scan.Substring(m.Index + m.Length)))
                    return Refuse($"calls {m.Value} with something other than exactly one integer literal within the bigint range (a single bigint key); not allowed.");
            }
        }
        if (sql.Contains("pg_advisory_xact_lock", StringComparison.OrdinalIgnoreCase) && AdvisoryLockLeftoverAfterBlankingStrictCalls(sql))
            return Refuse("calls pg_advisory_xact_lock in a form that is not one plain ASCII integer literal (a comment or an unusual character inside the call): a single bigint key written as one plain literal is required; not allowed.");
        if (CopyOrMerge().IsMatch(lexed.Code))
            return Refuse("contains COPY or MERGE (bulk or conditional data changes, including deletion and file access, that the guard does not judge); not allowed.");
        if (ForeignLanguage().IsMatch(lexed.Code))
            return Refuse("declares a function or block in a language other than sql or plpgsql (written unquoted); the guard cannot read it; not allowed.");

        // Trigger switching: only "ALTER TABLE <table> DISABLE TRIGGER <trigger>" followed later, in the same migration, by
        // "ALTER TABLE <table> ENABLE TRIGGER <trigger>" for exactly the same table and trigger, both as whole top-level statements.
        var disabled = new List<(string Table, string Trigger)>();
        var switched = new List<string>();     // every DISABLE of an accepted pair, as "table/trigger" (owner decision Q1: see EnsureAcceptableSet)
        var canonical = 0;
        var notNullDrops = new List<(string Table, string Column)>();
        var acceptedExecutes = 0;
        foreach (var raw in lexed.Statements)
        {
            var statement = Whitespace().Replace(raw, " ").Trim();
            if (statement.Length == 0) continue;
            if (TransactionControl().IsMatch(statement))
                return Refuse("contains a transaction-control statement (BEGIN/COMMIT/ROLLBACK/SAVEPOINT...); a migration runs in the runner's single transaction; not allowed.");
            if (CreateTriggerStatement().IsMatch(statement) && AnyExecute().Count(statement) == 1 && TriggerExecute().Count(statement) == 1) acceptedExecutes++;
            else if (PrivilegeStatement().IsMatch(statement) && AnyExecute().Count(statement) == PrivilegeExecute().Count(statement)) acceptedExecutes += AnyExecute().Count(statement);
            var drop = CanonicalNotNullDrop().Match(statement);
            if (drop.Success) { notNullDrops.Add((Key(drop.Groups[1].Value), Key(drop.Groups[2].Value))); continue; }
            var m = CanonicalTriggerSwitch().Match(statement);
            if (!m.Success) continue;
            canonical++;
            // Compared as tuples of name parts (never as one dotted string: a quoted name may itself contain a dot).
            var table = Key(m.Groups[1].Value);
            var trigger = Key(m.Groups[3].Value);
            if (m.Groups[3].Value.Equals("all", StringComparison.OrdinalIgnoreCase) || m.Groups[3].Value.Equals("user", StringComparison.OrdinalIgnoreCase))
                return Refuse($"switches TRIGGER {m.Groups[3].Value.ToUpperInvariant()}; only a single named trigger may be switched; not allowed.");
            var pair = (table, trigger);
            if (m.Groups[2].Value.Equals("DISABLE", StringComparison.OrdinalIgnoreCase))
            {
                if (disabled.Contains(pair)) return Refuse($"disables trigger {Show(trigger)} on {Show(table)} twice without re-enabling it; not allowed.");
                disabled.Add(pair);
                switched.Add($"{Show(table)}/{Show(trigger)}");
            }
            else
            {
                // A plain ENABLE of a named trigger only restores protection; it is accepted with or without a preceding DISABLE.
                disabled.Remove(pair);
            }
        }
        if (TriggerSwitch().Count(lexed.Scan) != canonical)
            return Refuse("switches a trigger or rule in a form other than the whole top-level statements \"ALTER TABLE <table> DISABLE TRIGGER <name>\" / " +
                          "\"ALTER TABLE <table> ENABLE TRIGGER <name>\" (for example ALL, USER, REPLICA, ALWAYS, RULE, several actions in one ALTER TABLE, or inside a DO block, function or string); not allowed.");
        // V-14 L-1: the raw text (line comments removed, block comments and strings NOT removed) must contain exactly as many whole "DROP NOT NULL" statements as were accepted; a statement text hidden in a block comment or string is refused fail-closed.
        if (NotNullDropText().Count(LegacyLineComment().Replace(sql, "")) != notNullDrops.Count)
            return Refuse("contains the text of a NOT NULL removal that is not a whole top-level statement (for example inside a block comment or a string); not allowed.");
        if (AnyNotNullDrop().Count(lexed.Scan) != notNullDrops.Count)
            return Refuse("removes NOT NULL in a form other than the whole top-level statement \"ALTER TABLE <table> ALTER COLUMN <column> DROP NOT NULL\" (for example inside a DO block, a function, a string or combined with other actions); not allowed.");
        if (AnyExecute().Count(lexed.Code) != acceptedExecutes)
            return Refuse("contains EXECUTE outside the two accepted forms (\"EXECUTE FUNCTION|PROCEDURE <name>(\" in a top-level CREATE TRIGGER, \"EXECUTE ON\" in a top-level GRANT/REVOKE): " +
                          "dynamic SQL, PREPARE/EXECUTE and any EXECUTE inside a DO block or function body cannot be read by the guard; not allowed.");
        if (disabled.Count > 0)
            return Refuse($"disables trigger {Show(disabled[0].Trigger)} on {Show(disabled[0].Table)} and does not re-enable exactly that trigger on exactly that table later in the same migration; not allowed.");

        var created = new HashSet<string>(StringComparer.Ordinal);
        var replaced = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in CreateFunction().Matches(lexed.Scan))
        {
            if (!m.Groups[2].Success)
                return Refuse("creates a function or procedure whose name the guard cannot read; not allowed.");
            var name = Parts(m.Groups[2].Value)[^1];     // compared by the function name only, whatever the schema or the argument list (stricter)
            created.Add(name);
            if (m.Groups[1].Success) replaced.Add(name);
        }
        switched.Sort(StringComparer.Ordinal);
        return new Analysis(null, created, replaced, switched, notNullDrops);
    }

    /// <summary>The parts of a (possibly schema-qualified) name: unquoted parts fold to lower case as PostgreSQL does, quoted ones keep their exact spelling.</summary>
    private static string[] Parts(string identifier) =>
        [.. Regex.Matches(identifier, Ident, RegexOptions.CultureInvariant).Select(p => p.Value.StartsWith('"') ? p.Value[1..^1].Replace("\"\"", "\"") : p.Value.ToLowerInvariant())];

    // NUL cannot occur in a PostgreSQL identifier, so the joined key is an unambiguous tuple.
    private static string Key(string identifier) => string.Join('\0', Parts(identifier));
    private static string Show(string key) => key.Replace('\0', '.');
}

/// <summary>
/// Reads migration SQL the way PostgreSQL does, far enough to tell code from comments and from literals: line comments, nested block
/// comments, string literals (plain, E'' with backslash escapes), quoted identifiers and dollar-quoted bodies. Dollar-quoted bodies
/// (functions, DO blocks) are read again as SQL, because that is how the server will run them.
/// </summary>
internal static partial class MigrationSqlLexer
{
    /// <param name="Scan">Comments removed; string literals and dollar-quoted bodies KEPT (bodies with their own comments removed). Used for "must not appear anywhere" rules.</param>
    /// <param name="Code">As <paramref name="Scan"/>, but the content of string literals is blanked. Used where a word inside a data string must not count.</param>
    /// <param name="Statements">The top-level statements of <paramref name="Code"/>, split at ";", each dollar-quoted body replaced by "$$".</param>
    internal sealed record Result(string Scan, string Code, IReadOnlyList<string> Statements);

    internal static Result Lex(string sql) => Lex(sql, nested: false, depth: 0);

    private static bool IsIdentChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '$' || c >= 0x80;

    /// <summary>The index of the first character after white space (the ASCII set of the server's scanner) and comments that start at <paramref name="i"/>.</summary>
    private static int SkipTrivia(string s, int i)
    {
        var n = s.Length;
        while (i < n)
        {
            if (s[i] is ' ' or '\t' or '\n' or '\r' or '\f' or '\v') { i++; continue; }
            if (s[i] == '-' && i + 1 < n && s[i + 1] == '-') { while (i < n && s[i] != '\n' && s[i] != '\r') i++; continue; }
            if (s[i] == '/' && i + 1 < n && s[i + 1] == '*')
            {
                var level = 1; i += 2;
                while (i < n && level > 0)
                {
                    if (s[i] == '/' && i + 1 < n && s[i + 1] == '*') { level++; i += 2; }
                    else if (s[i] == '*' && i + 1 < n && s[i + 1] == '/') { level--; i += 2; }
                    else i++;
                }
                continue;
            }
            break;
        }
        return i;
    }

    [GeneratedRegex(@"(?:\bAS|\bDO(?:\s+LANGUAGE\s+[A-Za-z_][A-Za-z0-9_]*)*)\s*(?:[Ee]|[Uu]&)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BodyPositionTail();

    [GeneratedRegex(@"\A\s*(?:CREATE\s+(?:OR\s+REPLACE\s+)?(?:FUNCTION|PROCEDURE)|DO)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BodyStatementStart();

    /// <summary>
    /// True when the literal that starts here can be the body of a function or DO block: it follows AS, or DO [LANGUAGE x], or it lies in a statement that starts with CREATE [OR REPLACE] FUNCTION|PROCEDURE or DO.
    /// (Fail closed: a data literal that is also treated as a body is only read more strictly.)
    /// </summary>
    private static bool IsBodyPosition(StringBuilder code, StringBuilder statement)
    {
        var tailStart = Math.Max(0, code.Length - 200);
        if (BodyPositionTail().IsMatch(code.ToString(tailStart, code.Length - tailStart))) return true;
        var k = 0;
        while (k < statement.Length && char.IsWhiteSpace(statement[k])) k++;
        return BodyStatementStart().IsMatch(statement.ToString(k, Math.Min(80, statement.Length - k)));
    }

    private static int HexValue(char c) => c is >= '0' and <= '9' ? c - '0' : c is >= 'a' and <= 'f' ? c - 'a' + 10 : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;

    private static int ReadHex(string t, int from, int maxDigits, out int digits)
    {
        var value = 0; digits = 0;
        while (digits < maxDigits && from + digits < t.Length && HexValue(t[from + digits]) >= 0) { value = value * 16 + HexValue(t[from + digits]); digits++; }
        return value;
    }

    private static void AppendCodePoint(StringBuilder b, int codePoint)
    {
        if (codePoint <= 0 || codePoint > 0x10FFFF || codePoint is >= 0xD800 and <= 0xDFFF)
            throw new MigrationException("a string literal has an escape for NUL, a surrogate or a value beyond U+10FFFF (not read by the guard)");
        b.Append(char.ConvertFromUtf32(codePoint));
    }

    /// <summary>
    /// The text a string literal stands for: "''" becomes "'"; in E'...' every backslash escape is decoded as PostgreSQL does (\b \f \n \r \t, \o \oo \ooo octal, \xh \xhh hex, \uXXXX, \UXXXXXXXX, and any other
    /// character after the backslash stands for itself); in U&'...' the escapes \XXXX, \+XXXXXX and \\. An octal or hex byte escape above 0x7F, NUL, a surrogate or a malformed escape is refused (fail closed).
    /// </summary>
    internal static string DecodeLiteral(string content, bool backslashEscapes, bool unicodeEscapes)
    {
        var b = new StringBuilder(content.Length);
        for (var j = 0; j < content.Length; j++)
        {
            var ch = content[j];
            if (ch == '\'' && j + 1 < content.Length && content[j + 1] == '\'') { b.Append('\''); j++; continue; }
            if (ch != '\\' || !(backslashEscapes || unicodeEscapes)) { b.Append(ch); continue; }
            if (j + 1 >= content.Length) throw new MigrationException("a string literal ends in an incomplete escape");
            var e = content[++j];
            if (unicodeEscapes)
            {
                if (e == '\\') { b.Append('\\'); continue; }
                int value, digits;
                if (e == '+') { value = ReadHex(content, j + 1, 6, out digits); if (digits != 6) throw new MigrationException("a U&'...' string has a malformed \\+XXXXXX escape"); j += 6; }
                else { value = ReadHex(content, j, 4, out digits); if (digits != 4) throw new MigrationException("a U&'...' string has a malformed \\XXXX escape"); j += 3; }
                AppendCodePoint(b, value);
                continue;
            }
            switch (e)
            {
                case 'b': b.Append('\b'); break;
                case 'f': b.Append('\f'); break;
                case 'n': b.Append('\n'); break;
                case 'r': b.Append('\r'); break;
                case 't': b.Append('\t'); break;
                case >= '0' and <= '7':
                {
                    var value = e - '0'; var k = 1;
                    while (k < 3 && j + 1 < content.Length && content[j + 1] is >= '0' and <= '7') { value = value * 8 + (content[++j] - '0'); k++; }
                    if (value is 0 or > 0x7F) throw new MigrationException("a string literal has an octal byte escape that is NUL or above 0x7F (not read by the guard)");
                    b.Append((char)value);
                    break;
                }
                case 'x':
                {
                    var value = ReadHex(content, j + 1, 2, out var digits);
                    if (digits == 0) { b.Append('x'); break; }
                    j += digits;
                    if (value is 0 or > 0x7F) throw new MigrationException("a string literal has a hex byte escape that is NUL or above 0x7F (not read by the guard)");
                    b.Append((char)value);
                    break;
                }
                case 'u':
                case 'U':
                {
                    var want = e == 'u' ? 4 : 8;
                    var value = ReadHex(content, j + 1, want, out var digits);
                    if (digits != want) throw new MigrationException("a string literal has a malformed \\u or \\U escape");
                    j += want;
                    AppendCodePoint(b, value);
                    break;
                }
                default:
                    // Fail closed: a backslash before an ASCII letter that is not an escape of the list above ("\v", "\q", "\R") would be read as the letter itself by the documented rule, but what the server
                    // makes of it is not something the guard may depend on (a vertical tab would turn "EXECUTE\vc" into two words). Any other character after the backslash stands for itself.
                    if (e is >= 'A' and <= 'Z' or >= 'a' and <= 'z')
                        throw new MigrationException($"an E'...' string has the backslash escape \\{e}, which is not one of \\b \\f \\n \\r \\t \\o \\x \\u \\U; spell the character itself (without the backslash) or use \\x, \\u or \\U");
                    b.Append(e);
                    break;
            }
        }
        return b.ToString();
    }

    private static Result Lex(string s, bool nested, int depth)
    {
        if (depth > 8) throw new MigrationException("dollar-quoted bodies are nested too deeply");
        var scan = new StringBuilder(s.Length);
        var code = new StringBuilder(s.Length);
        var statement = new StringBuilder();
        var statements = new List<string>();
        var n = s.Length;
        var i = 0;

        // Inside a dollar-quoted body the text may be plain data (not SQL), so an unterminated construct there is kept as text and
        // still scanned; at the top level PostgreSQL itself would refuse it, and so does the guard.
        void Unterminated(string what, int from)
        {
            if (!nested) throw new MigrationException($"unterminated {what}");
            var rest = s[from..];
            scan.Append(rest); code.Append(rest); statement.Append(rest);
        }
        void All(string text) { scan.Append(text); code.Append(text); statement.Append(text); }

        while (i < n)
        {
            var c = s[i];
            if (c == '-' && i + 1 < n && s[i + 1] == '-')
            {
                while (i < n && s[i] != '\n' && s[i] != '\r') i++;
                All(" ");
                continue;
            }
            if (c == '/' && i + 1 < n && s[i + 1] == '*')
            {
                var start = i; var level = 1; i += 2;
                while (i < n && level > 0)
                {
                    if (s[i] == '/' && i + 1 < n && s[i + 1] == '*') { level++; i += 2; }
                    else if (s[i] == '*' && i + 1 < n && s[i + 1] == '/') { level--; i += 2; }
                    else i++;
                }
                if (level > 0) { Unterminated("block comment", start); break; }
                All(" ");
                continue;
            }
            if (c == '\'')
            {
                // E'...' (the E being a token of its own) uses backslash escapes; U&'...' uses Unicode escapes; every other literal does not
                // (standard_conforming_strings is on by default, and the guard refuses any migration that mentions that setting).
                var escapes = i > 0 && (s[i - 1] == 'E' || s[i - 1] == 'e') && (i == 1 || !IsIdentChar(s[i - 2]));
                var unicode = i >= 2 && s[i - 1] == '&' && (s[i - 2] == 'U' || s[i - 2] == 'u') && (i == 2 || !IsIdentChar(s[i - 3]));
                var start = i; i++; var closed = false;
                while (i < n)
                {
                    if (escapes && s[i] == '\\') { i += 2; continue; }
                    if (s[i] == '\'')
                    {
                        if (i + 1 < n && s[i + 1] == '\'') { i += 2; continue; }
                        if (!escapes && s[i - 1] == '\\')
                            throw new MigrationException("a string literal ends in a backslash before its closing quote (read differently depending on server settings)");
                        i++; closed = true; break;
                    }
                    i++;
                }
                if (!closed) { Unterminated("string literal", start); break; }
                // Two literals separated only by white space and comments are ONE literal to the server when a line break lies between them (string continuation), and the
                // text after U&'...' may carry UESCAPE: neither is read by this lexer, so both are refused (fail closed; no migration uses them).
                var after = SkipTrivia(s, i);
                if (after < n && s[after] == '\'')
                    throw new MigrationException("a string literal is directly followed by another string literal (string continuation joins them into one literal, which the guard does not read; join them with || or write one literal; inside a data string a doubled quote pair such as ''A'' ''B'' looks like two literals: write it differently)");
                if (unicode && after + 7 <= n && string.Compare(s, after, "UESCAPE", 0, 7, StringComparison.OrdinalIgnoreCase) == 0 && (after + 7 == n || !IsIdentChar(s[after + 7])))
                    throw new MigrationException("a U&'...' string uses UESCAPE (another escape character is not read by the guard; use the default backslash escapes)");
                // The literal is read as the server reads it: quotes un-doubled and every escape decoded, so a keyword spelled through an escape (E'D\ROP', U&'\0044ROP',
                // 'DR''||''OP' in a body) is seen. The decoded text is read again as SQL (a literal can be a function or DO body in single quotes) and enters Scan
                // (decoded forms) and Code (so EXECUTE, COPY, MERGE and LANGUAGE inside a single-quoted body count exactly as in a dollar-quoted one).
                var rawContent = s.Substring(start + 1, i - start - 2);
                var decoded = DecodeLiteral(rawContent, escapes, unicode);
                Result inner;
                try { inner = Lex(decoded, nested: true, depth + 1); }
                catch (MigrationException e) when (!e.Message.StartsWith("the text of a string literal", StringComparison.Ordinal))
                {
                    // Every literal is read again as SQL (it may be a function or DO body); a data literal whose TEXT cannot be read that way is refused with the reason.
                    throw new MigrationException($"the text of a string literal cannot be read again as SQL: {e.Message}. The guard reads every literal this way because any literal can be a function or DO body; rewrite the data literal (see docs/MIGRATION-GUARD.md, \"String literals\", false positives)");
                }
                scan.Append(s, start, i - start);
                if (!string.Equals(decoded, rawContent, StringComparison.Ordinal)) scan.Append(' ').Append(decoded).Append(' ').Append(inner.Scan).Append(' ');
                // Only a literal that can be a function or DO body is SQL text for the Code rules; other literals are data (permission codes such as 'x.execute' exist) and stay blanked.
                if (IsBodyPosition(code, statement)) code.Append("' ").Append(inner.Code).Append(" '");
                else code.Append("''");
                statement.Append("''");
                continue;
            }
            if (c == '"')
            {
                // U&"..." is an identifier written with Unicode escapes: it can spell any name (also a guarded one) without the guard seeing it.
                if (i >= 2 && s[i - 1] == '&' && (s[i - 2] == 'U' || s[i - 2] == 'u') && (i == 2 || !IsIdentChar(s[i - 3])))
                    throw new MigrationException("an identifier is written with Unicode escapes (U&\"...\")");
                var start = i; i++; var closed = false;
                while (i < n)
                {
                    if (s[i] == '"') { if (i + 1 < n && s[i + 1] == '"') { i += 2; continue; } i++; closed = true; break; }
                    i++;
                }
                if (!closed) { Unterminated("quoted identifier", start); break; }
                All(s[start..i]);
                continue;
            }
            if (c == '$' && (i == 0 || !IsIdentChar(s[i - 1])))
            {
                // $$ or $tag$ (a tag is an identifier without "$"); "$1" is a parameter, not a quote.
                var j = i + 1;
                if (j < n && (char.IsLetter(s[j]) || s[j] == '_' || s[j] >= 0x80))
                    while (j < n && s[j] != '$' && IsIdentChar(s[j])) j++;
                if (j < n && s[j] == '$')
                {
                    var tag = s[i..(j + 1)];
                    var end = s.IndexOf(tag, j + 1, StringComparison.Ordinal);
                    if (end < 0) { Unterminated("dollar-quoted body", i); break; }
                    var inner = Lex(s[(j + 1)..end], nested: true, depth + 1);
                    scan.Append(' ').Append(inner.Scan).Append(' ');
                    code.Append(' ').Append(inner.Code).Append(' ');
                    statement.Append(" $$ ");
                    i = end + tag.Length;
                    // A literal that starts directly after a dollar quote is read by the server with its own prefix rules (E'..', U&'..'), the lexer's identifier rule would read it as a plain literal: refused.
                    if (i < n && (s[i] == '\'' || (i + 1 < n && s[i + 1] == '\'' && s[i] is 'E' or 'e') || (i + 2 < n && s[i + 1] == '&' && s[i + 2] == '\'' && s[i] is 'U' or 'u')))
                        throw new MigrationException("a string literal starts directly after a dollar-quoted string (put white space or an operator between them; the prefix rules for E'..' and U&'..' differ there)");
                    continue;
                }
            }
            if (c == '$' && i > 0 && (char.IsDigit(s[i - 1]) || s[i - 1] == '$'))
            {
                // "1$$...$$" or "$$...$$$$...$$": whether this "$" opens a dollar quote depends on details of the server's scanner.
                var j = i + 1;
                if (j < n && (char.IsLetter(s[j]) || s[j] == '_' || s[j] >= 0x80))
                    while (j < n && s[j] != '$' && IsIdentChar(s[j])) j++;
                if (j < n && s[j] == '$')
                    throw new MigrationException("a dollar quote opens directly after a digit or after another dollar quote (ambiguous)");
            }
            if (c == ';' && !nested)
            {
                statements.Add(statement.ToString());
                statement.Clear();
                scan.Append(c); code.Append(c);
                i++;
                continue;
            }
            All(c.ToString());
            i++;
        }
        if (statement.Length > 0) statements.Add(statement.ToString());
        return new Result(scan.ToString(), code.ToString(), statements);
    }
}
