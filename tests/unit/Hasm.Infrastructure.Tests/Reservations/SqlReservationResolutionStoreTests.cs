using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory.Reservations;
using Npgsql;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>
/// The PostgreSQL store of the reservation-resolution service has no database in these tests: statement text and parameter shape, names against the 0079 candidate, the SQLSTATE mapping and source-level ordering pins.
/// Behaviour against real PostgreSQL is the patch docs/strategy/mig/final/company/patches/pg-tests-resv-resolution-store.patch (NOT APPLIED, NOT EXECUTED).
/// </summary>
public class SqlReservationResolutionStoreTests
{
    private static string Root()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root); return root!;
    }

    private static string StoreSource() => File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Inventory", "Reservations", "SqlReservationResolutionStore.cs"));

    private static IEnumerable<(string Name, string Sql)> All() =>
    [
        ("LockReservations", ReservationResolutionSql.LockReservations), ("ActiveSum", ReservationResolutionSql.ActiveSum), ("PendingExists", ReservationResolutionSql.PendingExists),
        ("ReadResolution", ReservationResolutionSql.ReadResolution), ("ReadSelected", ReservationResolutionSql.ReadSelected), ("InsertRequest", ReservationResolutionSql.InsertRequest),
        ("InsertSelected", ReservationResolutionSql.InsertSelected), ("InsertApproval", ReservationResolutionSql.InsertApproval), ("Release", ReservationResolutionSql.Release), ("Now", ReservationResolutionSql.Now),
    ];

    [Fact]
    public void Every_statement_is_parameterized_with_no_quoted_literal_and_no_application_clock()
    {
        foreach (var (name, sql) in All())
        {
            Assert.DoesNotContain("'", sql);                       // no string literal at all: every value is a parameter
            Assert.DoesNotContain("now()", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("current_timestamp", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("clock_timestamp", sql, StringComparison.OrdinalIgnoreCase);
            Assert.False(Regex.IsMatch(sql, @"\b[0-9a-f]{8}-[0-9a-f]{4}-"), $"{name} embeds a uuid");
        }
        Assert.Equal(["@approval", "@by", "@id", "@reason", "@rev"], Params(ReservationResolutionSql.Release));
        Assert.Equal(["@by", "@id", "@req"], Params(ReservationResolutionSql.InsertApproval));
        Assert.Equal(["@by", "@i", "@id", "@reason", "@ref", "@shortfall", "@w"], Params(ReservationResolutionSql.InsertRequest));
        Assert.Equal(["@req", "@res", "@rev"], Params(ReservationResolutionSql.InsertSelected));
        Assert.Equal(["@i", "@ids", "@w"], Params(ReservationResolutionSql.LockReservations));
        Assert.Equal(["@i", "@w"], Params(ReservationResolutionSql.ActiveSum));
        Assert.Equal(["@ref"], Params(ReservationResolutionSql.PendingExists));
    }

    private static string[] Params(string sql) => [.. Regex.Matches(sql, "@[a-z]+").Select(m => m.Value).Distinct().OrderBy(x => x, StringComparer.Ordinal)];

    [Fact]
    public void Timestamps_are_database_side_for_request_approval_and_release_and_the_position_lock_is_for_update_in_ascending_id_order()
    {
        Assert.Contains("transaction_timestamp()", ReservationResolutionSql.InsertRequest);
        Assert.Contains("transaction_timestamp()", ReservationResolutionSql.InsertApproval);
        Assert.Contains($"{ReservationResolutionSql.RsReleasedAt} = transaction_timestamp()", ReservationResolutionSql.Release);
        Assert.Equal("SELECT transaction_timestamp()", ReservationResolutionSql.Now);
        // no timestamp or actor parameter exists for any of them
        Assert.DoesNotContain("@at", ReservationResolutionSql.InsertRequest); Assert.DoesNotContain("@at", ReservationResolutionSql.InsertApproval); Assert.DoesNotContain("@at", ReservationResolutionSql.Release);
        var l = ReservationResolutionSql.LockReservations;
        Assert.EndsWith($"ORDER BY {SqlReservedStockReader.Id} FOR UPDATE", l);
        Assert.Contains($"{SqlReservedStockReader.Id} = ANY(@ids)", l);
        Assert.Contains($"{SqlReservedStockReader.Item} = @i AND {SqlReservedStockReader.Warehouse} = @w", l);             // only rows of THIS position
    }

    [Fact]
    public void Release_is_the_0079_release_kind_2_compare_and_set_with_the_approval_id_as_resolution_ref()
    {
        var s = ReservationResolutionSql.Release;
        Assert.Equal(2, ReservationResolutionSql.ReleaseKindResolution);
        Assert.Equal(1, (int)ReservationStatus.Released); Assert.Equal(0, (int)ReservationStatus.Active);
        Assert.Contains($"{SqlReservedStockReader.Status} = 1", s);
        Assert.Contains($"{ReservationResolutionSql.RsReleaseKind} = 2", s);
        Assert.Contains($"{ReservationResolutionSql.RsResolutionRef} = @approval", s);
        Assert.Contains($"{ReservationResolutionSql.RsRevision} = {ReservationResolutionSql.RsRevision} + 1", s);
        Assert.EndsWith($"WHERE {SqlReservedStockReader.Id} = @id AND {SqlReservedStockReader.Status} = 0 AND {ReservationResolutionSql.RsRevision} = @rev", s);   // compare-and-set on status and revision
        Assert.StartsWith("UPDATE", s);
    }

    [Fact]
    public void The_approval_is_insert_only_unique_per_request_and_no_statement_updates_or_deletes_a_request_approval_or_selection()
    {
        Assert.StartsWith("INSERT", ReservationResolutionSql.InsertApproval);
        Assert.EndsWith($"ON CONFLICT ({ReservationResolutionSql.ApRequest}) DO NOTHING", ReservationResolutionSql.InsertApproval);
        foreach (var (_, sql) in All())
        {
            foreach (var t in new[] { ReservationResolutionSql.RqTable, ReservationResolutionSql.ApTable, ReservationResolutionSql.ItTable })
            {
                Assert.DoesNotMatch($@"(?i)\bUPDATE\s+{t}\b", sql);
                Assert.DoesNotMatch($@"(?i)\bDELETE\s+FROM\s+{t}\b", sql);
            }
        }
        // the only UPDATE of the whole store is the reservation release
        Assert.Equal(1, Regex.Matches(string.Join("\n", All().Select(a => a.Sql)), @"(?m)^UPDATE\b").Count);
        Assert.DoesNotContain("TRUNCATE", string.Join("\n", All().Select(a => a.Sql)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Physical_names_match_the_0079_candidate_generator_output()
    {
        var gen = File.ReadAllText(Path.Combine(Root(), "docs", "strategy", "mig", "final", "company", "CompanySchema.StockReservation.cs.candidate"));
        string Block(string cls) { var i = gen.IndexOf($"public static class {cls}\n", StringComparison.Ordinal); Assert.True(i >= 0, cls); return gen[i..gen.IndexOf("    }", i, StringComparison.Ordinal)]; }
        void Pin(string cls, params (string Logical, string Physical)[] pairs) { var b = Block(cls); foreach (var (l, p) in pairs) Assert.Contains($"public const string {l} = \"{p}\";", b); }
        var S = typeof(ReservationResolutionSql);
        Pin("ReservationResolutionRequest", ("Table", ReservationResolutionSql.RqTable), ("Id", ReservationResolutionSql.RqId), ("ItemId", ReservationResolutionSql.RqItem), ("WarehouseId", ReservationResolutionSql.RqWarehouse),
            ("ReversalReference", ReservationResolutionSql.RqRef), ("Shortfall", ReservationResolutionSql.RqShortfall), ("Reason", ReservationResolutionSql.RqReason), ("RequestedBy", ReservationResolutionSql.RqBy), ("RequestedAtUtc", ReservationResolutionSql.RqAt));
        Pin("ReservationResolution", ("Table", ReservationResolutionSql.ApTable), ("Id", ReservationResolutionSql.ApId), ("RequestId", ReservationResolutionSql.ApRequest), ("ApprovedBy", ReservationResolutionSql.ApBy), ("ApprovedAtUtc", ReservationResolutionSql.ApAt));
        Pin("ReservationResolutionItem", ("Table", ReservationResolutionSql.ItTable), ("RequestId", ReservationResolutionSql.ItRequest), ("ReservationId", ReservationResolutionSql.ItReservation), ("RevisionAtSelection", ReservationResolutionSql.ItRevision));
        Pin("StockReservation", ("PurposeReference", ReservationResolutionSql.RsPurpose), ("Reason", ReservationResolutionSql.RsReason), ("IdempotencyKey", ReservationResolutionSql.RsKey), ("RequestFingerprint", ReservationResolutionSql.RsFingerprint),
            ("CreatedBy", ReservationResolutionSql.RsCreatedBy), ("CreatedAtUtc", ReservationResolutionSql.RsCreatedAt), ("ReleasedBy", ReservationResolutionSql.RsReleasedBy), ("ReleasedAtUtc", ReservationResolutionSql.RsReleasedAt),
            ("ReleaseKind", ReservationResolutionSql.RsReleaseKind), ("ReleaseReason", ReservationResolutionSql.RsReleaseReason), ("ResolutionRef", ReservationResolutionSql.RsResolutionRef), ("Revision", ReservationResolutionSql.RsRevision),
            ("Table", SqlReservedStockReader.Table), ("Id", SqlReservedStockReader.Id), ("ItemId", SqlReservedStockReader.Item), ("WarehouseId", SqlReservedStockReader.Warehouse), ("Quantity", SqlReservedStockReader.Quantity), ("Status", SqlReservedStockReader.Status), ("ExpiresAtUtc", SqlReservedStockReader.Expires));
        Assert.NotNull(S);
    }

    [Theory]
    [InlineData("23505", null, ResolutionStoreFailure.Duplicate)]
    [InlineData("23503", null, ResolutionStoreFailure.ForeignKey)]
    [InlineData("23514", null, ResolutionStoreFailure.CheckViolation)]
    [InlineData("40001", null, ResolutionStoreFailure.Retryable)]
    [InlineData("40P01", null, ResolutionStoreFailure.Retryable)]
    [InlineData("42501", null, ResolutionStoreFailure.Privilege)]
    [InlineData("42P01", null, ResolutionStoreFailure.SchemaAbsent)]
    [InlineData("P0001", "a reservation of the request changed since it was selected (resolution_stale)", ResolutionStoreFailure.Stale)]
    [InlineData("P0001", "a resolution release needs a stored resolution record of the same position that names this reservation at its current revision (resolution_stale)", ResolutionStoreFailure.Stale)]
    [InlineData("P0001", "a resolution selects an ACTIVE reservation of its own position (resolution_stale; the requested set is frozen at the request's commit)", ResolutionStoreFailure.Stale)]
    [InlineData("P0001", "a resolution is approved by a different user than the requester (maker-checker)", ResolutionStoreFailure.GuardRefused)]
    [InlineData("P0001", null, ResolutionStoreFailure.GuardRefused)]
    [InlineData("XX000", null, ResolutionStoreFailure.Unknown)]
    [InlineData(null, null, ResolutionStoreFailure.Unknown)]
    public void Sqlstate_codes_map_to_fail_closed_outcomes(string? state, string? message, ResolutionStoreFailure expected) => Assert.Equal(expected, ResolutionSqlErrors.Map(state, message));

    [Fact]
    public void The_mapping_covers_the_codes_npgsql_exposes_for_a_real_PostgresException()
    {
        var e = new PostgresException("boom (resolution_stale)", "ERROR", "ERROR", PostgresErrorCodes.RaiseException);
        Assert.Equal(ResolutionStoreFailure.Stale, ResolutionSqlErrors.Map(e.SqlState, e.MessageText));
    }

    [Fact]
    public async Task The_default_reversal_source_knows_nothing_so_the_store_refuses_every_reversal_fail_closed()
    {
        var s = new UnavailableMandatoryReversalSource();
        Assert.Null(await s.FindAsync(null!, null, "REV-1", CancellationToken.None));
        Assert.Null(await s.OnHandAfterAsync(null!, null!, "REV-1", new ReversalFacts("REV-1", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public void Audit_events_are_truncated_to_the_audit_limit_and_keep_actor_subject_and_type()
    {
        var actor = Guid.NewGuid(); var subject = Guid.NewGuid();
        var ev = SqlReservationResolutionStore.ToEvent(new ReservationAuditEntry(ReservationResolutionAuditEvents.Approved, actor, subject, new string('x', 5000)));
        Assert.Equal(AuditEventData.MaxDetailLength, ev.Detail!.Length);
        Assert.Equal((actor, subject, ReservationResolutionAuditEvents.Approved), (ev.ActorUserId, ev.SubjectId, ev.EventType));
        Assert.Null(ev.TargetUserId);
    }

    [Fact]
    public void Source_order_position_lock_before_work_audit_appended_after_work_and_nothing_committed_by_the_store()
    {
        var s = StoreSource();
        var exec = s.IndexOf("transactions.ExecuteAsync(", StringComparison.Ordinal);
        var lockCall = s.IndexOf("costing.LockPositionsInWorkAsync(w, [(itemId, warehouseId)]", StringComparison.Ordinal);
        var work = s.IndexOf("await work(unit)", StringComparison.Ordinal);
        var audit = s.IndexOf("w.AppendAuditAsync(ToEvent(a), ct)", StringComparison.Ordinal);
        Assert.True(exec > 0 && lockCall > exec && work > lockCall && audit > work);
        Assert.Equal(1, Regex.Matches(s, @"\.AppendAuditAsync\(").Count);                        // the unit never appends: events are buffered and written LAST (audit stream lock last)
        Assert.DoesNotMatch(@"\.(CommitAsync|RollbackAsync|Commit|Rollback)\(", s);
        Assert.DoesNotContain("IsolationLevel", s);                                             // READ COMMITTED of the audited transaction: documented, reads after the lock must see committed rows
        Assert.DoesNotContain("pg_advisory", s);                                                 // never an advisory lock: only the engine's position row lock
        Assert.DoesNotMatch(@"new NpgsqlCommand\(\$""", s);                                      // no interpolated statement text in the store: every statement is a named constant
    }

    [Fact]
    public void Every_command_of_the_store_uses_a_named_statement_constant_and_the_unit_checks_the_actor_of_every_audit_entry()
    {
        var s = StoreSource();
        foreach (Match m in Regex.Matches(s, @"new NpgsqlCommand\(([^,]+),")) Assert.StartsWith("ReservationResolutionSql.", m.Groups[1].Value.Trim());
        foreach (Match m in Regex.Matches(s, @"Cmd\((ReservationResolutionSql\.\w+)\)")) Assert.NotEmpty(m.Groups[1].Value);
        Assert.Equal(3, Regex.Matches(s, @"audit\.ActorUserId != ").Count);                      // request, approval, release: the audited actor is the actor of the write
    }

    [Fact]
    public void The_store_is_inert_not_registered_no_route_and_the_gate_defaults_off()
    {
        foreach (var f in Directory.EnumerateFiles(Path.Combine(Root(), "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains("/obj/") && !p.Contains("/bin/")))
        {
            if (Path.GetFileName(f) is "SqlReservationResolutionStore.cs") continue;
            var t = File.ReadAllText(f);
            Assert.DoesNotContain("SqlReservationResolutionStore", t);
            Assert.DoesNotContain("UnavailableMandatoryReversalSource", t);
        }
        Assert.False(new ReservationResolutionGate().Enabled);
    }

    [Fact]
    public void The_active_sum_uses_the_ONE_shared_active_predicate_of_the_reservations_backend()
    {
        Assert.EndsWith($"AND {SqlReservedStockReader.ActivePredicate}", ReservationResolutionSql.ActiveSum);
        Assert.Contains($"{SqlReservedStockReader.Expires} > transaction_timestamp()", ReservationResolutionSql.ActiveSum);      // an expired reservation never counts toward the shortfall (mutant: expiry removed dies here)
        Assert.Contains($"{SqlReservedStockReader.Status} = {SqlReservedStockReader.ActiveLiteral}", ReservationResolutionSql.ActiveSum);
        Assert.Contains(SqlReservedStockReader.ActivePredicate, StoreSource().Replace("{SqlReservedStockReader.ActivePredicate}", SqlReservedStockReader.ActivePredicate));
    }

    [Fact]
    public void Pending_means_a_request_without_an_approval_row_and_the_shortfall_refuses_a_source_that_names_another_position()
    {
        var p = ReservationResolutionSql.PendingExists;                                  // review L-3 (M3): a request with an approval is no longer pending
        Assert.Contains($"NOT EXISTS (SELECT 1 FROM {ReservationResolutionSql.ApTable} a WHERE a.{ReservationResolutionSql.ApRequest} = r.{ReservationResolutionSql.RqId})", p);
        Assert.Contains($"r.{ReservationResolutionSql.RqRef} = @ref", p);
        var s = StoreSource();                                                           // review L-3 (M4): the facts of the source must be of THIS position, else no conflict (refused by the caller)
        Assert.Contains("if (facts is null || facts.ItemId != item || facts.WarehouseId != warehouse) return 0m;", s);
        Assert.Contains("?? throw new ReservationResolutionStoreException(ResolutionStoreFailure.SourceUnavailable", s);
        // review L-3 (M9): the selection and approval reads are keyed by the request id and ordered; the lock statement filters by the position
        Assert.Contains($"WHERE x.{ReservationResolutionSql.ItRequest} = @id ORDER BY x.{ReservationResolutionSql.ItReservation}", ReservationResolutionSql.ReadSelected);
        Assert.EndsWith($"WHERE r.{ReservationResolutionSql.RqId} = @id", ReservationResolutionSql.ReadResolution);
        Assert.Contains($"LEFT JOIN {ReservationResolutionSql.ApTable} a ON a.{ReservationResolutionSql.ApRequest} = r.{ReservationResolutionSql.RqId}", ReservationResolutionSql.ReadResolution);
    }

    [Fact]
    public void No_IReservationReversalPoster_implementation_exists_in_the_production_assemblies_so_the_approval_stays_fail_closed()
    {
        // lead decision (M-1/G-6): the port is extended LATER (poster on the unit's own CompanyAuditedWork); until then NO implementation may exist. This test fails when one appears.
        // source scan over ALL production sources (Hasm.Api and Hasm.Admin DLLs are not test references, so reflection alone cannot see them; review M-1)
        foreach (var f in Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains("/obj/") && !p.Contains("/bin/")))
        {
            var t = File.ReadAllText(f);
            Assert.False(Regex.IsMatch(t, @"(class|record|struct)\s+\w+[^{;=]*:[^{;=]*\bIReservationReversalPoster\b"), $"{f} implements IReservationReversalPoster: extend the port (decision of M-1) and review before adding one");
            Assert.DoesNotMatch(@"new\s+IReservationReversalPoster\b", t);
        }
        // reflection (review N-1): every production assembly reachable from the infrastructure assembly or present next to it; an implementation through a derived interface counts too
        var port = typeof(IReservationReversalPoster);
        var seen = new Dictionary<string, System.Reflection.Assembly>();
        void Add(System.Reflection.Assembly a) { if (a.GetName().Name is { } n && n.StartsWith("Hasm.", StringComparison.Ordinal) && !n.Contains("Tests", StringComparison.Ordinal) && seen.TryAdd(n, a)) foreach (var r in a.GetReferencedAssemblies()) { try { Add(System.Reflection.Assembly.Load(r)); } catch (IOException) { } } }
        Add(typeof(ReservationResolutionService).Assembly);
        foreach (var dll in new[] { "Hasm.Api", "Hasm.Admin" }.Select(n => Path.Combine(AppContext.BaseDirectory, n + ".dll")).Where(File.Exists)) Add(System.Reflection.Assembly.LoadFrom(dll));
        Assert.Contains("Hasm.Infrastructure", seen.Keys);
        foreach (var a in seen.Values)
        {
            Type[] types; try { types = a.GetTypes(); } catch (System.Reflection.ReflectionTypeLoadException e) { types = [.. e.Types.Where(t => t is not null)!]; }
            var impl = types.Where(t => t != port && !t.IsInterface && port.IsAssignableFrom(t)).Select(t => t.FullName).ToArray();
            Assert.True(impl.Length == 0, $"{a.GetName().Name} implements IReservationReversalPoster ({string.Join(", ", impl)}): extend the port (decision of M-1) and review before adding one");
        }
    }

    [Fact]
    public void The_store_exposes_its_company_for_the_wiring_cross_check_and_has_no_dead_write_flag()
    {
        var s = StoreSource();
        Assert.Contains("public Guid CompanyId => companyId;", s);
        Assert.DoesNotContain("Wrote", s);
    }
}
