using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Updates;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 4.4 CT-1: the database steps of D-175 (quiesce, copies, migration, reopen) and the D-176 rollback by rename, over a fault-injecting in-memory <see cref="IUpdateDatabaseOps"/>, together with the real journal, staging and file steps.
/// A failure at EVERY step, a power loss at every journal record and at every database operation, the rollback after the point of no return (fail closed), the approval gate and the audit events. The PostgreSQL implementation is covered by
/// <c>UpdateDatabaseOpsTests</c> in the integration project.
/// </summary>
public sealed class UpdateDatabaseStepsTests : IDisposable
{
    private static readonly DateTimeOffset Created = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly (string Id, ECDsa Key, string Pem) publisher = UpdateSigningKeys.Generate();
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-updb-" + Guid.NewGuid().ToString("N"));
    private int counter;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public UpdateDatabaseStepsTests() => Directory.CreateDirectory(root);
    public void Dispose() { publisher.Key.Dispose(); try { Directory.Delete(root, true); } catch (IOException) { } }

    [Fact]
    public void The_live_database_session_termination_only_signals_client_backends()
    {
        // an autovacuum worker on the live database is a superuser backend: signalling it gives 42501 (hosted CI flake); only client sessions are terminated
        Assert.Contains("backend_type = 'client backend'", NpgsqlUpdateDatabaseOps.TerminateClientBackendsSql, StringComparison.Ordinal);
        Assert.Contains("datname = @d", NpgsqlUpdateDatabaseOps.TerminateClientBackendsSql, StringComparison.Ordinal);
        Assert.Contains("pid <> pg_backend_pid()", NpgsqlUpdateDatabaseOps.TerminateClientBackendsSql, StringComparison.Ordinal);   // the rename path (TerminateDatabaseSessionsAsync) uses this same constant (review Low)
    }

    // ---------------------------------------------------------------- fixtures

    private sealed class PowerLoss() : UpdateJournalException("power_loss");
    private sealed class FakeDb(string data, List<string> facts) { public string? Owner { get; set; } public string Data { get; set; } = data; public List<string> Facts { get; set; } = facts; public bool Allow { get; set; } = true; public HashSet<string> Revoked { get; } = []; }
    private sealed class FakeRole(bool login, int limit) { public bool Login { get; set; } = login; public int Limit { get; set; } = limit; }

    private sealed class FakeOps : IUpdateDatabaseOps
    {
        public readonly Dictionary<string, FakeDb> Dbs = new(StringComparer.Ordinal)
        {
            ["sysdb"] = new("old", ["db.acl=sys", "class.public.a|acl=rt_sys:r"]),
            ["comp1"] = new("old", ["db.acl=c1", "class.public.b|acl=rt_c1:r"]),
            ["comp2"] = new("old", ["db.acl=c2", "class.public.c|acl=rt_c2:r"]),
        };
        public readonly Dictionary<string, FakeRole> Roles = new() { ["rt_sys"] = new(true, 10), ["rt_c1"] = new(true, 5), ["rt_c2"] = new(true, 7) };
        public readonly List<string> Log = [];
        public bool Locked;
        public int Sessions;                                  // sessions that survive the termination
        public bool CorruptCopyFacts;                         // the copy comes out with different grants
        public bool CorruptRestoredFacts;                     // after the rename-back the live database carries different grants
        public string? FailOp; public int FailNth = 1;       // throw a coded failure at the Nth call of this operation
        public int CrashAtCall;                               // throw a power loss at the Nth call overall
        private int total; private readonly Dictionary<string, int> counts = [];
        public Action<string>? OnCall;

        public static readonly UpdateDbTarget[] All =
        [
            new("system", UpdateTargetKind.System, "sysdb", null, "rt_sys"),
            new("11111111111111111111111111111111", UpdateTargetKind.Company, "comp1", Guid.Parse("11111111-1111-1111-1111-111111111111"), "rt_c1"),
            new("22222222222222222222222222222222", UpdateTargetKind.Company, "comp2", Guid.Parse("22222222-2222-2222-2222-222222222222"), "rt_c2"),
        ];

        private void Hit(string op)
        {
            total++; counts[op] = counts.GetValueOrDefault(op) + 1; Log.Add(op); OnCall?.Invoke(op);
            if (CrashAtCall == total) throw new PowerLoss();
            if (FailOp == op && counts[op] == FailNth) throw new UpdateApplyException("injected_" + op);
        }

        /// <summary>A REAL read, like the registry of the live system database: it fails when the system database does not exist under its name (between the two renames of a rollback), and lists only companies whose database exists.</summary>
        public Task<IReadOnlyList<UpdateDbTarget>> ListTargetsAsync(CancellationToken ct)
        {
            Hit("targets");
            if (!Dbs.ContainsKey("sysdb")) throw new UpdateApplyException(UpdateDbCodes.TargetsUnreadable);
            return Task.FromResult<IReadOnlyList<UpdateDbTarget>>(All.Where(t => Dbs.ContainsKey(t.LiveName)).ToList());
        }
        public Task<IReadOnlyList<RoleFacts>> ReadRolesAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
        {
            Hit("read-roles");
            return Task.FromResult<IReadOnlyList<RoleFacts>>(Roles.OrderBy(r => r.Key).Select(r => new RoleFacts(r.Key, r.Value.Login, r.Value.Limit, false, false, false, false, false, false, [])).ToList());
        }
        public Task SetRoleLoginAsync(string role, bool canLogin, int connectionLimit, CancellationToken ct) { Hit("set-role"); Roles[role].Login = canLogin; Roles[role].Limit = connectionLimit; return Task.CompletedTask; }
        public Task TerminateRoleSessionsAsync(IReadOnlyList<string> roles, CancellationToken ct) { Hit("terminate-roles"); return Task.CompletedTask; }
        public Task<int> CountRoleSessionsAsync(IReadOnlyList<string> roles, CancellationToken ct) { Hit("count-sessions"); return Task.FromResult(Sessions); }
        public Task AcquireExclusiveLockAsync(CancellationToken ct) { Hit("lock"); Locked = true; return Task.CompletedTask; }
        public Task ReleaseExclusiveLockAsync(CancellationToken ct) { Hit("unlock"); Locked = false; return Task.CompletedTask; }
        public Task<bool> DatabaseExistsAsync(string database, CancellationToken ct) { Hit("exists"); return Task.FromResult(Dbs.ContainsKey(database)); }
        public Task CreateCopyAsync(UpdateDbTarget live, string copy, CancellationToken ct)
        {
            Hit("create-copy");
            if (Dbs.ContainsKey(copy)) throw new UpdateApplyException(UpdateDbCodes.CopyExists);
            if (live.Kind == UpdateTargetKind.Company) { Dbs[live.LiveName].Allow = false; Hit("copy-window"); }       // the TEMPLATE copy switches connections off; a power loss here must not leave the company unreachable
            Dbs[copy] = new(Dbs[live.LiveName].Data, [.. Dbs[live.LiveName].Facts]);
            if (live.Kind == UpdateTargetKind.Company) Dbs[live.LiveName].Allow = true;
            if (CorruptCopyFacts) Dbs[copy].Facts.Add("class.public.stray|acl=PUBLIC:r");
            return Task.CompletedTask;
        }
        public Task MarkOwnedByUpdateAsync(string database, string updateId, CancellationToken ct) { Hit("mark"); Dbs[database].Owner = updateId; return Task.CompletedTask; }
        public Task<bool> IsOwnedByUpdateAsync(string database, string updateId, CancellationToken ct) { Hit("owned"); return Task.FromResult(Dbs.TryGetValue(database, out var d) && d.Owner == updateId); }
        public Task ApplyDatabasePropertiesAsync(string live, string copy, CancellationToken ct) { Hit("apply-props"); return Task.CompletedTask; }
        public Task<IReadOnlyList<string>> ReadGrantFactsAsync(string database, CancellationToken ct)
        {
            Hit("read-facts");
            var facts = Dbs[database].Facts.ToList();
            if (CorruptRestoredFacts && database is "sysdb" or "comp1" or "comp2" && Dbs[database].Data == "old" && Log.Contains("rename")) facts.Add("class.public.drift|acl=PUBLIC:r");
            facts.Sort(StringComparer.Ordinal);
            return Task.FromResult<IReadOnlyList<string>>(facts);
        }
        public Task<bool> IsConnectionAllowedAsync(string database, CancellationToken ct) { Hit("is-allowed"); return Task.FromResult(Dbs.TryGetValue(database, out var d) && d.Allow); }
        public Task SetAllowConnectionsAsync(string database, bool allow, CancellationToken ct) { Hit("allow"); Dbs[database].Allow = allow; return Task.CompletedTask; }
        public Task TerminateDatabaseSessionsAsync(string database, CancellationToken ct) { Hit("terminate-db"); if (database == "sysdb") Locked = false; return Task.CompletedTask; }
        public Task RenameDatabaseAsync(string from, string to, CancellationToken ct)
        {
            Hit("rename");
            if (!Dbs.TryGetValue(from, out var db) || Dbs.ContainsKey(to)) throw new UpdateApplyException(UpdateDbCodes.RenameFailed);
            Dbs.Remove(from); Dbs[to] = db;
            return Task.CompletedTask;
        }
        public Task DropDatabaseAsync(string database, CancellationToken ct) { Hit("drop"); Dbs.Remove(database); return Task.CompletedTask; }
        public Task RevokeRuntimePrivilegesAsync(string database, IReadOnlyList<string> roles, CancellationToken ct) { Hit("revoke"); foreach (var r in roles) Dbs[database].Revoked.Add(r); return Task.CompletedTask; }
        public Task<IReadOnlyList<string>?> ReadMigrationNamesAsync(UpdateDbTarget target, CancellationToken ct)
        {
            Hit("read-journal");
            var migrated = Dbs[target.LiveName].Data == "migrated";
            return Task.FromResult<IReadOnlyList<string>?>(migrated ? [target.Kind == UpdateTargetKind.System ? "s1" : "c1"] : ["old"]);
        }
    }

    private sealed class FakeMigrator(FakeOps ops) : IUpdateMigrator
    {
        public string? FailTag; public string? FlipLoginForTag; public Action? OnMigrate;
        public readonly List<string> Order = [];
        public Task MigrateAsync(UpdateRunContext context, UpdateDbTarget target, CancellationToken ct)
        {
            Order.Add(target.Tag); OnMigrate?.Invoke();
            ops.Dbs[target.LiveName].Data = "migrated";
            ops.Dbs[target.LiveName].Facts.Add("class.public.new_table|acl=" + target.RuntimeRole + ":r");
            if (FlipLoginForTag == target.Tag) ops.Roles[target.RuntimeRole!].Login = true;
            if (FailTag == target.Tag) throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAudit : IUpdateAuditWriter
    {
        public readonly List<(short Code, string Detail)> Events = [];
        public short? FailOnCode;
        public Action<short>? OnWrite;
        public Task WriteAsync(short eventType, string detail, CancellationToken ct)
        {
            OnWrite?.Invoke(eventType);
            if (FailOnCode == eventType) throw new InvalidOperationException("audit unavailable");
            Events.Add((eventType, detail)); return Task.CompletedTask;
        }
    }

    private sealed class NoProofs : IUpdateHealthProofs
    {
        public Task<UpdateHealthProof> CatalogPrivilegesAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct) => Task.FromResult(UpdateHealthProof.Pass);
        public Task<UpdateHealthProof> AuditHeadsAsync(UpdateRunContext context, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct) => Task.FromResult(UpdateHealthProof.Pass);
        public Task<UpdateHealthProof> KeyIdsAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct) => Task.FromResult(UpdateHealthProof.Pass);
        public Task<UpdateHealthProof> NewBinaryHealthAsync(UpdateRunContext context, CancellationToken ct) => Task.FromResult(UpdateHealthProof.Pass);
    }

    private sealed class NoFacts : IUpdatePreflightFacts
    {
        public Task<IReadOnlyList<LiveDatabaseFacts>> ReadLiveFactsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<AdminPrivilegeFacts?> ReadAdminPrivilegesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<RoleFacts>?> ReadRuntimeRolesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<DatabaseSize>?> ReadDatabaseSizesAsync(CancellationToken ct) => throw new NotSupportedException();
        public long? PayloadBytes(UpdateManifest manifest) => throw new NotSupportedException();
        public long? FreeBytes(string directory) => throw new NotSupportedException();
    }

    private sealed class NoLocks : IUpdateWindowLocks
    {
        private sealed class L(UpdateWindowLockKind k) : IUpdateWindowLock { public UpdateWindowLockKind Kind => k; public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
        public Task<IUpdateWindowLock?> TryAcquireAsync(UpdateWindowLockKind kind, CancellationToken ct) => Task.FromResult<IUpdateWindowLock?>(new L(kind));
    }

    private sealed class FakeGate(string? code = null) : IUpdateApprovalGate
    {
        public readonly List<UpdateApprovalContext> Calls = [];
        public Task<string?> ClaimAsync(UpdateApprovalContext context, CancellationToken ct) { Calls.Add(context); return Task.FromResult(code); }
    }

    private sealed class OkBackup : IUpdatePreUpdateBackup { public int Runs; public Task<string> RunAsync(CancellationToken ct) { Runs++; return Task.FromResult("run-1"); } }
    private sealed class Health(bool ok) : IUpdateHealthCheck { public Task<bool> CheckAsync(UpdateRunContext c, CancellationToken ct) => Task.FromResult(ok); }

    private sealed class Rig
    {
        public required FakeOps Ops; public required FakeMigrator Migrator; public required FakeAudit Audit; public required OkBackup Backup;
        public required string State; public required string Install; public required string Id; public required string Package;
        public bool Healthy = true; public IUpdateApprovalGate? Gate; public UpdateWindowLockHolder? Locks;
        public UpdateApplyPorts Ports() => new(Backup, Healthy ? new UpdateDatabaseHealthCheck(Ops) : new Health(false),
            UpdateDatabaseSteps.Quiesce(Ops, Audit), UpdateDatabaseSteps.Copies(Ops, FakeOps.All), UpdateDatabaseSteps.Migrate(Ops, Migrator, FakeOps.All), UpdateDatabaseSteps.OnApplied(Audit), UpdateDatabaseSteps.Reopen(Ops, FakeOps.All), Gate, Audit, Locks);
    }

    private Rig NewRig(string previous = "1.1.0")
    {
        var n = ++counter;
        var state = Path.Combine(root, "s" + n, "state"); var install = Path.Combine(root, "s" + n, "install");
        Directory.CreateDirectory(state); Directory.CreateDirectory(install);
        Directory.CreateDirectory(Path.Combine(install, "versions", previous)); File.WriteAllText(Path.Combine(install, "versions", previous, "api.bin"), "old");
        UpdateActivePointer.Switch(install, previous, "seed");
        var ops = new FakeOps();
        return new Rig { Ops = ops, Migrator = new FakeMigrator(ops), Audit = new FakeAudit(), Backup = new OkBackup(), State = state, Install = install, Id = Guid.NewGuid().ToString("N"), Package = Package() };
    }

    private UpdateTrust Trust() => new(1, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Active)]);

    private string Package()
    {
        var files = new (string Path, byte[] Bytes)[] { ("payload/win-x64/api.bin", Encoding.UTF8.GetBytes("backend")), ("notes/release-notes.en.md", Encoding.UTF8.GetBytes("# n")) };
        var manifest = new Dictionary<string, object>
        {
            ["formatVersion"] = 1, ["product"] = "hasm", ["version"] = "1.2.0", ["buildId"] = "b1", ["createdUtc"] = Created, ["signingKeyId"] = publisher.Id,
            ["upgradeFrom"] = new { min = "1.0.0", max = "1.1.9" }, ["platforms"] = new[] { "win-x64" },
            ["database"] = new { systemLevel = 1, companyLevel = 1, migrations = new[] { new { database = "system", name = "s1", checksum = "aa" }, new { database = "company", name = "c1", checksum = "bb" } } },
            ["postgresMajorVersions"] = new[] { 16 },
            ["apiCompatibility"] = new { level = 3, desktopClients = new { min = "1.0.0", max = "1.2.0" } },
            ["trust"] = new { version = 2, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "active" } } },
            ["entries"] = files.Select(f => new { path = f.Path, size = (long)f.Bytes.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(f.Bytes)), platform = f.Path.StartsWith("notes/") ? "any" : "win-x64" }).ToArray(),
        };
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, Json);
        var sig = UpdateSigningKeys.Sign(publisher.Key, publisher.Id, manifestBytes);
        var path = Path.Combine(root, $"pkg{++counter}.hup");
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        Add(zip, UpdatePackageVerifier.ManifestName, manifestBytes); Add(zip, UpdatePackageVerifier.SignatureName, sig.ToBytes());
        foreach (var f in files) Add(zip, f.Path, f.Bytes);
        return path;
    }
    private static void Add(ZipArchive zip, string name, byte[] bytes) { using var s = zip.CreateEntry(name, CompressionLevel.Optimal).Open(); s.Write(bytes); }

    private UpdateRunContext Ctx(Rig r) => new(r.Id, r.State, r.Install, r.Package, Trust(), null, "win-x64", "1.1.0");
    private static UpdateApplyEngine Engine(Rig r, Action<int, bool>? fault = null) => new(new UpdateApplyJournal(r.State) { Fault = fault }, r.Ports().Plan());

    /// <summary>Everything of the old installation is back: live names carry the OLD data and the ORIGINAL grants, roles have their original attributes, no copy name is left, the lock is released and the files are pristine.</summary>
    private static void AssertRestored(Rig r, bool retainedMayExist = true)
    {
        foreach (var t in FakeOps.All)
        {
            Assert.True(r.Ops.Dbs.TryGetValue(t.LiveName, out var live), "live database missing: " + t.Tag);
            Assert.Equal("old", live!.Data);
            Assert.DoesNotContain(live.Facts, f => f.Contains("new_table", StringComparison.Ordinal));
            Assert.True(live.Allow, "connections must be allowed on the restored database");
            Assert.False(r.Ops.Dbs.ContainsKey(UpdateDbNaming.CopyName(r.Id, t.LiveName)), "a copy name is left behind");
            var retained = UpdateDbNaming.RetainedName(r.Id, t.LiveName);
            if (r.Ops.Dbs.TryGetValue(retained, out var failed))
            {
                Assert.True(retainedMayExist);
                Assert.False(failed.Allow);
                Assert.Contains(t.RuntimeRole!, failed.Revoked);
            }
        }
        Assert.True(r.Ops.Roles["rt_sys"].Login && r.Ops.Roles["rt_c1"].Login && r.Ops.Roles["rt_c2"].Login);
        Assert.Equal([10, 5, 7], [r.Ops.Roles["rt_sys"].Limit, r.Ops.Roles["rt_c1"].Limit, r.Ops.Roles["rt_c2"].Limit]);
        Assert.False(r.Ops.Locked);
        Assert.False(File.Exists(Path.Combine(r.State, UpdateFileSteps.MarkerName)));
        Assert.False(Directory.Exists(Path.Combine(r.Install, "versions", "1.2.0")));
        Assert.Equal("1.1.0", UpdateActivePointer.Read(r.Install));
    }

    // ---------------------------------------------------------------- success path

    [Fact]
    public async Task A_successful_update_blocks_the_roles_copies_migrates_in_order_audits_and_reopens()
    {
        var r = NewRig();
        var states = new List<(string Op, bool Locked, bool SysLogin)>();
        r.Ops.OnCall = op => { if (op == "create-copy") states.Add((op, r.Ops.Locked, r.Ops.Roles["rt_sys"].Login)); };
        var result = await Engine(r).RunAsync(Ctx(r));
        Assert.Equal(UpdateRunResult.Applied, result);
        Assert.All(states, s => { Assert.True(s.Locked); Assert.False(s.SysLogin); });          // every copy is taken inside the lock with the runtime roles blocked
        Assert.Equal(["system", "11111111111111111111111111111111", "22222222222222222222222222222222"], r.Migrator.Order);
        Assert.Equal([UpdateAuditEvents.UpdateStarted, UpdateAuditEvents.UpdateApplied], r.Audit.Events.Select(e => e.Code));
        Assert.All(FakeOps.All, t => Assert.Equal("migrated", r.Ops.Dbs[t.LiveName].Data));
        // the copies stay (released only by the operator) and lost every runtime privilege; the roles are back
        Assert.All(FakeOps.All, t => { var c = r.Ops.Dbs[UpdateDbNaming.CopyName(r.Id, t.LiveName)]; Assert.Equal("old", c.Data); Assert.False(c.Allow); Assert.Contains(t.RuntimeRole!, c.Revoked); });
        Assert.True(r.Ops.Roles["rt_sys"].Login && r.Ops.Roles["rt_c1"].Login && r.Ops.Roles["rt_c2"].Login);
        Assert.False(r.Ops.Locked);
        Assert.Equal(1, r.Backup.Runs);
        Assert.Equal("1.2.0", UpdateActivePointer.Read(r.Install));
        Assert.DoesNotContain(r.Audit.Events, e => e.Detail.Contains("sysdb") || e.Detail.Contains("comp1"));    // only ids, versions and tags, never a physical name
    }

    [Fact]
    public async Task The_started_event_is_written_before_the_first_copy_and_no_audit_write_sits_between_the_copies_and_the_outcome()
    {
        var r = NewRig();
        var order = new List<string>();
        r.Ops.OnCall = op => { if (op == "create-copy") order.Add("copy"); };
        r.Audit.OnWrite = code => order.Add("audit-" + code);
        r.Migrator.FailTag = "11111111111111111111111111111111";
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r).RunAsync(Ctx(r)));
        var firstCopy = order.IndexOf("copy");
        Assert.Equal("audit-2030", order[0]);                                // UpdateStarted first
        Assert.True(order.IndexOf("audit-2030") < firstCopy);
        Assert.DoesNotContain(order.Skip(firstCopy), x => x.StartsWith("audit-", StringComparison.Ordinal));   // nothing audited between the copies and the settled outcome (no audit_stream_truncated after the rename-back)
    }

    [Fact]
    public async Task The_role_snapshot_is_durable_and_journaled_before_the_first_ALTER_ROLE()
    {
        var r = NewRig();
        var checks = 0;
        r.Ops.OnCall = op =>
        {
            if (op != "set-role" || checks > 0) return;
            checks++;
            var j = new UpdateApplyJournal(r.State);
            Assert.True(File.Exists(Path.Combine(r.State, UpdateRoleSnapshotFile.NameFor(r.Id))));                      // the snapshot file exists and was flushed
            Assert.Contains("quiesce", j.Observe().IntentSteps);                                                    // and its hash is already in the journal
            Assert.Matches("^roles=[0-9a-f]{64};n=3$", j.Observe().IntentDetails["quiesce"]);
        };
        await Engine(r).RunAsync(Ctx(r));
        Assert.Equal(1, checks);
    }

    // ---------------------------------------------------------------- a failure at every step rolls back to the old databases

    public static IEnumerable<object[]> Failures() =>
    [
        ["lock", 1], ["set-role", 1], ["terminate-roles", 1], ["count-sessions", 1], ["create-copy", 1], ["create-copy", 2], ["create-copy", 3], ["apply-props", 1], ["apply-props", 3], ["allow", 1],
        ["read-roles", 2], ["read-facts", 5],
    ];

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task A_failure_in_any_database_operation_rolls_back_and_restores_the_old_state(string op, int nth)
    {
        var r = NewRig();
        r.Ops.FailOp = op; r.Ops.FailNth = nth;
        var result = await Engine(r).RunAsync(Ctx(r));
        Assert.Equal(UpdateRunResult.RolledBack, result);
        AssertRestored(r);
        Assert.Equal(UpdateOutcome.RolledBack, new UpdateApplyJournal(r.State).Observe().Outcome);
    }

    [Theory]
    [InlineData("system", 1)]
    [InlineData("11111111111111111111111111111111", 2)]
    [InlineData("22222222222222222222222222222222", 3)]
    public async Task A_failed_migration_on_any_database_rolls_back_every_migrated_database_by_rename(string failingTag, int migratedCount)
    {
        var r = NewRig();
        r.Migrator.FailTag = failingTag;
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r).RunAsync(Ctx(r)));
        Assert.Equal(migratedCount, r.Migrator.Order.Count);
        AssertRestored(r);
        // each migrated database was renamed to a retained name (not dropped) and sealed
        foreach (var t in FakeOps.All.Take(migratedCount))
        {
            var retained = r.Ops.Dbs[UpdateDbNaming.RetainedName(r.Id, t.LiveName)];
            Assert.Equal("migrated", retained.Data); Assert.False(retained.Allow);
        }
        Assert.Contains("migration_failed", new UpdateApplyJournal(r.State).Observe().FailureCode);
        Assert.Equal([UpdateAuditEvents.UpdateStarted], r.Audit.Events.Select(e => e.Code));          // no UpdateApplied: the rollback never reopened
    }

    [Fact]
    public async Task A_copy_whose_grants_differ_from_live_is_refused_and_dropped()
    {
        var r = NewRig();
        r.Ops.CorruptCopyFacts = true;
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r).RunAsync(Ctx(r)));
        Assert.Equal(UpdateDbCodes.CopyGrantsDiffer, new UpdateApplyJournal(r.State).Observe().FailureCode);
        AssertRestored(r, retainedMayExist: false);
        Assert.Empty(r.Migrator.Order);                                                       // no migration ran
    }

    [Fact]
    public async Task A_database_that_only_carries_the_copy_name_is_refused_never_dropped_and_never_renamed_into_live()
    {
        var r = NewRig();
        var foreign = UpdateDbNaming.CopyName(r.Id, "comp2");
        r.Ops.Dbs[foreign] = new("foreign", ["db.acl=foreign"]);                              // not created by this update: no marker
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r).RunAsync(Ctx(r)));
        Assert.Equal(UpdateDbCodes.CopyExists, new UpdateApplyJournal(r.State).Observe().FailureCode);
        Assert.Equal("foreign", r.Ops.Dbs[foreign].Data);                                     // still there, untouched
        foreach (var t in FakeOps.All) Assert.Equal("old", r.Ops.Dbs[t.LiveName].Data);
        Assert.True(r.Ops.Roles["rt_sys"].Login && r.Ops.Roles["rt_c1"].Login && r.Ops.Roles["rt_c2"].Login);

        // and a rename-back never takes an unmarked database into the live name
        var r2 = NewRig(); r2.Migrator.FailTag = "system";
        r2.Ops.OnCall = op => { if (op == "mark") r2.Ops.Dbs[UpdateDbNaming.CopyName(r2.Id, "sysdb")].Owner = null; };     // the marker is lost (a tampered or foreign database)
        Assert.Equal(UpdateRunResult.RollbackFailed, await Engine(r2).RunAsync(Ctx(r2)));
        Assert.Equal("migrated", r2.Ops.Dbs["sysdb"].Data);                                   // live not replaced
        Assert.False(r2.Ops.Roles["rt_sys"].Login);
    }

    [Fact]
    public async Task Sessions_that_survive_the_termination_refuse_the_update_before_any_copy()
    {
        var r = NewRig();
        r.Ops.Sessions = 1;
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r).RunAsync(Ctx(r)));
        Assert.Equal(UpdateDbCodes.QuiesceSessionsRemain, new UpdateApplyJournal(r.State).Observe().FailureCode);
        Assert.DoesNotContain("create-copy", r.Ops.Log);
        AssertRestored(r, retainedMayExist: false);
    }

    [Fact]
    public async Task A_role_changed_by_the_migration_fails_the_update_and_rolls_it_back()
    {
        var r = NewRig();
        r.Migrator.FlipLoginForTag = "11111111111111111111111111111111";
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r).RunAsync(Ctx(r)));
        Assert.Equal(UpdateDbCodes.RoleChangedByUpdate, new UpdateApplyJournal(r.State).Observe().FailureCode);
        AssertRestored(r);
    }

    [Fact]
    public async Task A_failing_health_check_and_a_failing_applied_event_roll_back_while_still_before_the_point_of_no_return()
    {
        var r = NewRig(); r.Healthy = false;
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r).RunAsync(Ctx(r)));
        AssertRestored(r);

        var r2 = NewRig(); r2.Audit.FailOnCode = UpdateAuditEvents.UpdateApplied;
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r2).RunAsync(Ctx(r2)));
        AssertRestored(r2);
        Assert.Equal("applied-marker", new UpdateApplyJournal(r2.State).Observe().FailedStep);
    }

    [Fact]
    public async Task The_database_health_check_compares_every_journal_with_the_signed_manifest()
    {
        var r = NewRig();
        var check = new UpdateDatabaseHealthCheck(r.Ops);
        var staged = UpdateStaging.Extract(r.Package, Trust(), null, Path.Combine(r.State, "staging"), r.Id);
        var ctx = Ctx(r); ctx.Staging = staged;
        Assert.False(await check.CheckAsync(ctx, default));                       // nothing migrated: the journals still carry the old names
        foreach (var t in FakeOps.All) r.Ops.Dbs[t.LiveName].Data = "migrated";
        Assert.True(await check.CheckAsync(ctx, default));
        r.Ops.Dbs["comp2"].Data = "old";
        Assert.False(await check.CheckAsync(ctx, default));                       // one company behind is enough to fail
    }

    // ---------------------------------------------------------------- power loss and resume

    [Fact]
    public async Task A_power_loss_at_every_journal_record_resumes_to_the_old_state()
    {
        // count the records of a failing run first
        var probe = NewRig(); probe.Migrator.FailTag = "11111111111111111111111111111111";
        await Engine(probe).RunAsync(Ctx(probe));
        var total = new UpdateApplyJournal(probe.State).Observe().Records;
        Assert.True(total > 20);
        for (var n = 1; n <= total; n++)
            foreach (var before in new[] { true, false })
            {
                var r = NewRig(); r.Migrator.FailTag = "11111111111111111111111111111111";
                var stopped = await Engine(r, (rec, b) => { if (rec == n && b == before) throw new PowerLoss(); }).RunAsync(Ctx(r));
                if (stopped == UpdateRunResult.Stopped) await ResumeUntilSettled(r);
                AssertRestored(r);
                var outcome = new UpdateApplyJournal(r.State).Observe().Outcome;
                Assert.True(outcome is UpdateOutcome.RolledBack or UpdateOutcome.None, $"record {n} before={before}: {outcome}");
            }
    }

    private async Task ResumeUntilSettled(Rig r)
    {
        r.Ops.Locked = false;                  // the process died: its database session, and with it the advisory lock, is gone
        for (var i = 0; i < 4; i++)
        {
            UpdateRunResult result;
            try { result = await Engine(r).ResumeAsync(Ctx(r)); }
            catch (UpdateApplyException ex) when (ex.Code == "update_journal_empty") { return; }       // the power loss hit before the first record was durable: nothing happened
            if (result != UpdateRunResult.Stopped) { Assert.Equal(UpdateRunResult.RolledBack, result); return; }
        }
        Assert.Fail("the resume did not settle");
    }

    [Fact]
    public async Task A_power_loss_at_every_database_operation_of_a_failing_run_and_of_its_rollback_resumes_from_the_observed_state()
    {
        var probe = NewRig(); probe.Migrator.FailTag = "22222222222222222222222222222222";
        await Engine(probe).RunAsync(Ctx(probe));
        var calls = probe.Ops.Log.Count;
        Assert.True(calls > 60);
        for (var n = 1; n <= calls; n++)
        {
            var r = NewRig(); r.Migrator.FailTag = "22222222222222222222222222222222"; r.Ops.CrashAtCall = n;
            var first = await Engine(r).RunAsync(Ctx(r));
            r.Ops.CrashAtCall = 0;
            if (first == UpdateRunResult.Stopped) await ResumeUntilSettled(r);
            // the ONE window that can leave a copy-named database is a power loss between CREATE DATABASE and its ownership marker: that orphan is never marked (so it was never renamed or dropped by mistake) and the operator removes it
            foreach (var t in FakeOps.All)
                if (r.Ops.Dbs.TryGetValue(UpdateDbNaming.CopyName(r.Id, t.LiveName), out var orphan)) { Assert.Null(orphan.Owner); r.Ops.Dbs.Remove(UpdateDbNaming.CopyName(r.Id, t.LiveName)); }
            AssertRestored(r);
        }
    }

    [Fact]
    public async Task A_power_loss_inside_each_compensation_of_the_rename_switch_is_resumable()
    {
        // a crash after the live database was renamed away but before the copy was renamed back leaves NO live name: the next rollback finishes from the observed names
        var r = NewRig(); r.Migrator.FailTag = "system";
        var renames = 0;
        r.Ops.OnCall = op => { if (op == "rename" && ++renames == 2) throw new PowerLoss(); };
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r).RunAsync(Ctx(r)));
        Assert.False(r.Ops.Dbs.ContainsKey("sysdb"));                       // between the two renames
        r.Ops.OnCall = null;
        await ResumeUntilSettled(r);
        AssertRestored(r);
    }

    // ---------------------------------------------------------------- LB-1 (f) forward resume

    private static string[] ResumeArgs(Rig r) => ["update-resume", "--state-dir", r.State, "--install-dir", r.Install];

    [Fact]
    public async Task A_failed_reopen_is_resumed_forward_the_roles_log_in_again_and_no_rename_happens()
    {
        var r = NewRig();
        var reopened = false;
        r.Audit.OnWrite = code => { if (code == UpdateAuditEvents.UpdateApplied) reopened = true; };
        r.Ops.OnCall = op => { if (reopened && op == "set-role") throw new UpdateApplyException(UpdateDbCodes.ReopenFailed); };
        Assert.Equal(UpdateRunResult.ForwardFailed, await Engine(r).RunAsync(Ctx(r)));
        Assert.False(r.Ops.Roles["rt_sys"].Login);
        r.Ops.OnCall = null;
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateForwardResume.Ok, UpdateForwardResume.Run(ResumeArgs(r), o, e, r.Ports()));
        Assert.Equal(UpdateOutcome.Applied, new UpdateApplyJournal(r.State).Observe().Outcome);
        Assert.True(r.Ops.Roles["rt_sys"].Login && r.Ops.Roles["rt_c1"].Login);
        Assert.DoesNotContain("rename", r.Ops.Log);
        Assert.All(FakeOps.All, t => Assert.Equal("migrated", r.Ops.Dbs[t.LiveName].Data));
        Assert.Equal(1, r.Audit.Events.Count(x => x.Code == UpdateAuditEvents.UpdateApplied));   // the point of no return is never re-run
    }

    [Fact]
    public async Task A_forward_resume_that_fails_again_stays_closed_and_can_be_retried()
    {
        var r = NewRig();
        var reopened = false;
        r.Audit.OnWrite = code => { if (code == UpdateAuditEvents.UpdateApplied) reopened = true; };
        r.Ops.OnCall = op => { if (reopened && op == "set-role") throw new UpdateApplyException(UpdateDbCodes.ReopenFailed); };
        Assert.Equal(UpdateRunResult.ForwardFailed, await Engine(r).RunAsync(Ctx(r)));
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateForwardResume.Failed, UpdateForwardResume.Run(ResumeArgs(r), o, e, r.Ports()));
        Assert.Contains("failed again", e.ToString());
        Assert.False(r.Ops.Roles["rt_sys"].Login);
        r.Ops.OnCall = null;
        Assert.Equal(UpdateForwardResume.Ok, UpdateForwardResume.Run(ResumeArgs(r), new StringWriter(), new StringWriter(), r.Ports()));
        Assert.True(r.Ops.Roles["rt_sys"].Login);
    }

    private sealed class CountingLocks : IUpdateWindowLocks
    {
        public int Taken, Freed;
        public Task<IUpdateWindowLock?> TryAcquireAsync(UpdateWindowLockKind kind, CancellationToken ct) { Taken++; return Task.FromResult<IUpdateWindowLock?>(new L(this, kind)); }
        private sealed class L(CountingLocks o, UpdateWindowLockKind k) : IUpdateWindowLock { public UpdateWindowLockKind Kind => k; public ValueTask DisposeAsync() { o.Freed++; return ValueTask.CompletedTask; } }
    }

    private static string[] RollbackArgs(Rig r) => ["update-rollback", "--state-dir", r.State, "--install-dir", r.Install];

    [Fact]
    public async Task D2_the_forward_resume_command_takes_the_four_window_locks_before_the_engine_and_releases_them()
    {
        var r = NewRig(); var first = new CountingLocks(); r.Locks = new UpdateWindowLockHolder(first);
        var reopened = false;
        r.Audit.OnWrite = code => { if (code == UpdateAuditEvents.UpdateApplied) reopened = true; };
        r.Ops.OnCall = op => { if (reopened && op == "set-role") throw new UpdateApplyException(UpdateDbCodes.ReopenFailed); };
        Assert.Equal(UpdateRunResult.ForwardFailed, await Engine(r).RunAsync(Ctx(r)));
        Assert.Equal(4, first.Taken);
        await r.Locks.DisposeAsync();                                                   // the first process died: its lock sessions are gone
        r.Ops.OnCall = null;
        var second = new CountingLocks(); r.Locks = new UpdateWindowLockHolder(second);
        Assert.Equal(UpdateForwardResume.Ok, UpdateForwardResume.Run(ResumeArgs(r), new StringWriter(), new StringWriter(), r.Ports()));
        Assert.Equal(4, second.Taken);                                                  // re-taken by the NEW process BEFORE the engine ran
        Assert.Equal(4, second.Freed);                                                  // and released when the command ended
    }

    [Fact]
    public async Task D2_the_rollback_command_takes_the_four_window_locks_before_compensating()
    {
        var r = NewRig(); var first = new CountingLocks(); r.Locks = new UpdateWindowLockHolder(first);
        r.Ops.CrashAtCall = 20;
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r).RunAsync(Ctx(r)));
        r.Ops.CrashAtCall = 0;
        await r.Locks.DisposeAsync();
        var second = new CountingLocks(); r.Locks = new UpdateWindowLockHolder(second);
        UpdateApplyCommands.Run(RollbackArgs(r), new StringWriter(), new StringWriter(), r.Ports());
        Assert.Equal(UpdateOutcome.RolledBack, new UpdateApplyJournal(r.State).Observe().Outcome);
        Assert.Equal(4, second.Taken);
        Assert.Equal(4, second.Freed);
    }

    [Fact]
    public async Task D2_rollback_and_resume_refuse_window_locks_unavailable_when_the_journal_shows_a_window_but_no_holder_is_composed()
    {
        var r = NewRig(); r.Locks = new UpdateWindowLockHolder(new CountingLocks());
        r.Ops.CrashAtCall = 20;
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r).RunAsync(Ctx(r)));
        r.Ops.CrashAtCall = 0; await r.Locks.DisposeAsync(); r.Locks = null;
        var calls = r.Ops.Log.Count;
        using var e1 = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(RollbackArgs(r), new StringWriter(), e1, r.Ports()));
        Assert.Contains("window_locks_unavailable", e1.ToString());
        Assert.Equal(calls, r.Ops.Log.Count);                                           // nothing compensated
        Assert.NotEqual(UpdateOutcome.RolledBack, new UpdateApplyJournal(r.State).Observe().Outcome);
        // the forward resume: a journal past the point of no return with an open window
        var r2 = NewRig(); r2.Locks = new UpdateWindowLockHolder(new CountingLocks());
        var reopened = false;
        r2.Audit.OnWrite = code => { if (code == UpdateAuditEvents.UpdateApplied) reopened = true; };
        r2.Ops.OnCall = op => { if (reopened && op == "set-role") throw new UpdateApplyException(UpdateDbCodes.ReopenFailed); };
        Assert.Equal(UpdateRunResult.ForwardFailed, await Engine(r2).RunAsync(Ctx(r2)));
        r2.Ops.OnCall = null; await r2.Locks.DisposeAsync(); r2.Locks = null;
        var calls2 = r2.Ops.Log.Count;
        using var e2 = new StringWriter();
        Assert.Equal(UpdateForwardResume.Failed, UpdateForwardResume.Run(ResumeArgs(r2), new StringWriter(), e2, r2.Ports()));
        Assert.Contains("window_locks_unavailable", e2.ToString());
        Assert.Equal(calls2, r2.Ops.Log.Count);
        Assert.Equal(UpdateOutcome.ForwardFailed, new UpdateApplyJournal(r2.State).Observe().Outcome);
    }

    [Fact]
    public async Task An_ambiguous_stop_inside_the_point_of_no_return_is_refused_by_the_forward_resume_and_changes_nothing()
    {
        var r = NewRig();
        r.Audit.OnWrite = code => { if (code == UpdateAuditEvents.UpdateApplied) throw new PowerLoss(); };
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r).RunAsync(Ctx(r)));
        r.Audit.OnWrite = null;
        var calls = r.Ops.Log.Count;
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateForwardResume.Failed, UpdateForwardResume.Run(ResumeArgs(r), o, e, r.Ports()));
        Assert.Contains("point_of_no_return_ambiguous", e.ToString());
        Assert.Equal(calls, r.Ops.Log.Count);
        Assert.False(r.Ops.Roles["rt_sys"].Login);
    }

    [Fact]
    public async Task The_forward_resume_is_refused_before_the_point_of_no_return_and_after_a_rollback_and_an_applied_update()
    {
        var r = NewRig(); r.Migrator.FailTag = "system";
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r).RunAsync(Ctx(r)));
        using var e1 = new StringWriter();
        Assert.Equal(UpdateForwardResume.Failed, UpdateForwardResume.Run(ResumeArgs(r), new StringWriter(), e1, r.Ports()));
        Assert.Contains("update_rolled_back", e1.ToString());
        var r2 = NewRig(); r2.Ops.CrashAtCall = 20;
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r2).RunAsync(Ctx(r2)));       // interrupted BEFORE the point of no return
        r2.Ops.CrashAtCall = 0;
        using var e2 = new StringWriter();
        Assert.Equal(UpdateForwardResume.Failed, UpdateForwardResume.Run(ResumeArgs(r2), new StringWriter(), e2, r2.Ports()));
        Assert.Contains("resume_forward_not_offered", e2.ToString());
        Assert.False(r2.Ops.Roles["rt_sys"].Login);
        var r3 = NewRig();
        Assert.Equal(UpdateRunResult.Applied, await Engine(r3).RunAsync(Ctx(r3)));
        using var e3 = new StringWriter();
        Assert.Equal(UpdateForwardResume.Failed, UpdateForwardResume.Run(ResumeArgs(r3), new StringWriter(), e3, r3.Ports()));
        Assert.Contains("update_already_applied", e3.ToString());
    }

    [Fact]
    public void The_forward_resume_arguments_are_strict_and_an_unwired_command_refuses()
    {
        Assert.NotNull(UpdateForwardResume.Parse(["update-resume", "--state-dir", Path.GetFullPath(root), "--install-dir", Path.GetFullPath(root)]));
        Assert.Null(UpdateForwardResume.Parse(["update-resume", "--state-dir", Path.GetFullPath(root)]));
        Assert.Null(UpdateForwardResume.Parse(["update-resume", "--state-dir", "rel", "--install-dir", "rel2"]));
        Assert.Null(UpdateForwardResume.Parse(["update-resume", "--state-dir", Path.GetFullPath(root), "--state-dir", Path.GetFullPath(root)]));
        Assert.Null(UpdateForwardResume.Parse(["update-resume", "--state-dir", Path.GetFullPath(root), "--platform", "x"]));
        Assert.Null(UpdateForwardResume.Parse(["update-rollback", "--state-dir", Path.GetFullPath(root), "--install-dir", Path.GetFullPath(root)]));
        using var e = new StringWriter();
        Assert.Equal(UpdateForwardResume.Failed, UpdateForwardResume.Run(["update-resume", "--state-dir", Path.GetFullPath(root), "--install-dir", Path.GetFullPath(root)], new StringWriter(), e, null));
        Assert.Contains("update_apply_not_wired", e.ToString());
        Assert.Equal(UpdateForwardResume.Usage, UpdateForwardResume.Run(["update-resume"], new StringWriter(), new StringWriter(), null));
        Assert.DoesNotContain(UpdateForwardResume.CommandName, UpdateApplyCommands.Commands);      // not one of the three wired commands: Cloud dispatches it
    }

    // ---------------------------------------------------------------- LB-1 (h) commit and release

    private sealed class FakeInstaller : IUpdateTrustInstaller
    {
        public readonly List<int> Installed = []; public bool Fail;
        public Task InstallAsync(UpdateTrust candidate, CancellationToken ct) { if (Fail) throw new IOException("disk"); Installed.Add(candidate.Version); return Task.CompletedTask; }
    }

    private UpdateTrust TrustV(int v) => new(v, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Active)]);
    private static string[] CommitArgs(Rig r, string verb = "update-commit", string op = "admin.one") => [verb, "--state-dir", r.State, "--operator", op];

    private async Task<Rig> AppliedRig()
    {
        var r = NewRig();
        Assert.Equal(UpdateRunResult.Applied, await Engine(r).RunAsync(Ctx(r)));
        return r;
    }

    [Fact]
    public async Task Commit_installs_the_successor_trust_list_first_then_writes_the_record_and_the_audit_event()
    {
        var r = await AppliedRig(); var inst = new FakeInstaller();
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Ok, UpdateCommitRelease.RunCommit(CommitArgs(r), o, e, new UpdateCommitPorts(TrustV(1), TrustV(2), inst, r.Audit)));
        Assert.Equal([2], inst.Installed);
        Assert.Equal(UpdateOutcome.Committed, new UpdateApplyJournal(r.State).Observe().Outcome);
        var ev = r.Audit.Events.Last();
        Assert.Equal(UpdateAuditEvents.UpdateCommitted, ev.Code);
        Assert.Contains($"id={new UpdateApplyJournal(r.State).Read().Records[0].Detail.Split(';')[0][3..]};by=admin.one;trust=2", ev.Detail);
    }

    [Fact]
    public async Task A_trust_regression_or_a_failing_installer_leaves_the_update_Applied_and_uncommitted()
    {
        var r = await AppliedRig(); var inst = new FakeInstaller();
        using var e = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunCommit(CommitArgs(r), new StringWriter(), e, new UpdateCommitPorts(TrustV(3), TrustV(2), inst, r.Audit)));     // lower version
        Assert.Contains("trust_list_regression", e.ToString());
        Assert.Empty(inst.Installed);
        var changed = new UpdateTrust(1, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Retired, Created)]);
        using var e2 = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunCommit(CommitArgs(r), new StringWriter(), e2, new UpdateCommitPorts(TrustV(1), changed, inst, r.Audit)));   // same version, changed key status
        Assert.Contains("trust_list_regression", e2.ToString());
        using var e3 = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunCommit(CommitArgs(r), new StringWriter(), e3, new UpdateCommitPorts(TrustV(1), TrustV(2), new FakeInstaller { Fail = true }, r.Audit)));
        Assert.Contains("file_unreadable", e3.ToString());
        Assert.Equal(UpdateOutcome.Applied, new UpdateApplyJournal(r.State).Observe().Outcome);
        Assert.DoesNotContain(r.Audit.Events, x => x.Code == UpdateAuditEvents.UpdateCommitted);
    }

    [Fact]
    public async Task Commit_is_refused_unless_Applied_and_twice_and_an_audit_outage_does_not_undo_it()
    {
        var r = NewRig(); r.Migrator.FailTag = "system";
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(r).RunAsync(Ctx(r)));
        using var e1 = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunCommit(CommitArgs(r), new StringWriter(), e1, new UpdateCommitPorts(TrustV(1), null, new FakeInstaller(), r.Audit)));
        Assert.Contains("update_not_applied", e1.ToString());
        var r2 = await AppliedRig(); r2.Audit.FailOnCode = UpdateAuditEvents.UpdateCommitted;
        using var e2 = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Ok, UpdateCommitRelease.RunCommit(CommitArgs(r2), new StringWriter(), e2, new UpdateCommitPorts(TrustV(1), null, new FakeInstaller(), r2.Audit)));
        Assert.Contains("audit_write_failed", e2.ToString());
        Assert.Equal(UpdateOutcome.Committed, new UpdateApplyJournal(r2.State).Observe().Outcome);
        using var e3 = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunCommit(CommitArgs(r2), new StringWriter(), e3, new UpdateCommitPorts(TrustV(1), null, new FakeInstaller(), r2.Audit)));
        Assert.Contains("update_already_committed", e3.ToString());
    }

    [Fact]
    public async Task Release_drops_only_the_owned_copies_removes_the_marker_archives_the_journal_and_audits()
    {
        var r = await AppliedRig();
        Assert.Equal(UpdateCommitRelease.Ok, UpdateCommitRelease.RunCommit(CommitArgs(r), new StringWriter(), new StringWriter(), new UpdateCommitPorts(TrustV(1), null, new FakeInstaller(), r.Audit)));
        foreach (var t in FakeOps.All) Assert.True(r.Ops.Dbs.ContainsKey(UpdateDbNaming.CopyName(r.Id, t.LiveName)));      // the copies exist until released
        var id = r.Id;
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Ok, UpdateCommitRelease.RunRelease(CommitArgs(r, "update-release"), o, e, new UpdateReleasePorts(r.Ops, r.Audit)));
        foreach (var t in FakeOps.All) { Assert.False(r.Ops.Dbs.ContainsKey(UpdateDbNaming.CopyName(id, t.LiveName))); Assert.Equal("migrated", r.Ops.Dbs[t.LiveName].Data); }   // live untouched
        Assert.False(File.Exists(Path.Combine(r.State, UpdateFileSteps.MarkerName)));
        Assert.False(File.Exists(Path.Combine(r.State, UpdateApplyJournal.FileName)));
        Assert.True(File.Exists(Path.Combine(r.State, $"update-journal-{id}.archived.jsonl")));               // archived, never deleted
        Assert.Equal(UpdateAuditEvents.UpdateReleased, r.Audit.Events.Last().Code);
        // the next update may begin: the journal is empty again
        Assert.Equal(0, new UpdateApplyJournal(r.State).Observe().Records);
    }

    [Fact]
    public async Task Release_checks_the_archive_name_BEFORE_dropping_anything_and_sweeps_only_owned_trial_copies()
    {
        var r = await AppliedRig();
        Assert.Equal(UpdateCommitRelease.Ok, UpdateCommitRelease.RunCommit(CommitArgs(r), new StringWriter(), new StringWriter(), new UpdateCommitPorts(TrustV(1), null, new FakeInstaller(), r.Audit)));
        var archive = Path.Combine(r.State, $"update-journal-{r.Id}.archived.jsonl");
        File.WriteAllText(archive, "old");
        var events = r.Audit.Events.Count;
        using var e = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunRelease(CommitArgs(r, "update-release"), new StringWriter(), e, new UpdateReleasePorts(r.Ops, r.Audit)));
        Assert.Contains("journal_archive_exists", e.ToString());
        foreach (var t in FakeOps.All) Assert.True(r.Ops.Dbs.ContainsKey(UpdateDbNaming.CopyName(r.Id, t.LiveName)));      // nothing dropped
        Assert.True(File.Exists(Path.Combine(r.State, UpdateFileSteps.MarkerName)));                                         // marker kept
        Assert.Equal(events, r.Audit.Events.Count);                                                                          // nothing audited
        File.Delete(archive);
        var ownedTrial = UpdateDbNaming.TrialName(r.Id, FakeOps.All[0].LiveName); var foreignTrial = UpdateDbNaming.TrialName(r.Id, FakeOps.All[1].LiveName);
        r.Ops.Dbs[ownedTrial] = new("x", []) { Owner = r.Id }; r.Ops.Dbs[foreignTrial] = new("y", []) { Owner = "foreign" };
        Assert.Equal(UpdateCommitRelease.Ok, UpdateCommitRelease.RunRelease(CommitArgs(r, "update-release"), new StringWriter(), new StringWriter(), new UpdateReleasePorts(r.Ops, r.Audit)));
        Assert.False(r.Ops.Dbs.ContainsKey(ownedTrial));                                                                      // M-2 sweep
        Assert.True(r.Ops.Dbs.ContainsKey(foreignTrial));                                                                     // never a foreign database
        Assert.Equal(UpdateAuditEvents.UpdateReleased, r.Audit.Events.Last().Code);
    }

    [Fact]
    public async Task Release_refuses_an_uncommitted_update_a_foreign_marker_and_a_copy_that_is_not_ours_and_is_idempotent()
    {
        var r = await AppliedRig();
        using var e1 = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunRelease(CommitArgs(r, "update-release"), new StringWriter(), e1, new UpdateReleasePorts(r.Ops, r.Audit)));
        Assert.Contains("update_not_committed", e1.ToString());
        UpdateCommitRelease.RunCommit(CommitArgs(r), new StringWriter(), new StringWriter(), new UpdateCommitPorts(TrustV(1), null, new FakeInstaller(), r.Audit));
        r.Ops.Dbs[UpdateDbNaming.CopyName(r.Id, FakeOps.All[0].LiveName)].Owner = null;             // a copy that lost our mark
        using var e2 = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunRelease(CommitArgs(r, "update-release"), new StringWriter(), e2, new UpdateReleasePorts(r.Ops, r.Audit)));
        Assert.Contains("copy_not_owned", e2.ToString());
        Assert.True(r.Ops.Dbs.ContainsKey(UpdateDbNaming.CopyName(r.Id, FakeOps.All[0].LiveName)));   // never dropped
        Assert.True(File.Exists(Path.Combine(r.State, UpdateApplyJournal.FileName)));                  // nothing archived
        r.Ops.Dbs[UpdateDbNaming.CopyName(r.Id, FakeOps.All[0].LiveName)].Owner = r.Id;
        File.WriteAllText(Path.Combine(r.State, UpdateFileSteps.MarkerName), Guid.NewGuid().ToString("N") + "\n");
        using var e3 = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunRelease(CommitArgs(r, "update-release"), new StringWriter(), e3, new UpdateReleasePorts(r.Ops, r.Audit)));
        Assert.Contains("update_in_progress", e3.ToString());
        File.WriteAllText(Path.Combine(r.State, UpdateFileSteps.MarkerName), r.Id + "\n");
        // a first release that dropped some copies and then stopped is simply re-run
        r.Ops.Dbs.Remove(UpdateDbNaming.CopyName(r.Id, FakeOps.All[1].LiveName));
        Assert.Equal(UpdateCommitRelease.Ok, UpdateCommitRelease.RunRelease(CommitArgs(r, "update-release"), new StringWriter(), new StringWriter(), new UpdateReleasePorts(r.Ops, r.Audit)));
    }

    [Fact]
    public void Commit_and_release_arguments_are_strict_and_the_commands_refuse_when_not_wired()
    {
        var abs = Path.GetFullPath(root);
        Assert.NotNull(UpdateCommitRelease.Parse(["update-commit", "--state-dir", abs, "--operator", "admin.one"]));
        Assert.NotNull(UpdateCommitRelease.Parse(["update-release", "--state-dir", abs, "--operator", "a@b"]));
        Assert.Null(UpdateCommitRelease.Parse(["update-commit", "--state-dir", abs]));
        Assert.Null(UpdateCommitRelease.Parse(["update-commit", "--state-dir", "rel", "--operator", "x"]));
        Assert.Null(UpdateCommitRelease.Parse(["update-commit", "--state-dir", abs, "--operator", "bad;login"]));
        Assert.Null(UpdateCommitRelease.Parse(["update-commit", "--state-dir", abs, "--operator", "a b"]));
        Assert.Null(UpdateCommitRelease.Parse(["update-commit", "--state-dir", abs, "--operator", new string('a', 65)]));
        Assert.Null(UpdateCommitRelease.Parse(["update-apply", "--state-dir", abs, "--operator", "x"]));
        using var e = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunCommit(["update-commit", "--state-dir", abs, "--operator", "x"], new StringWriter(), e, null));
        Assert.Contains("update_apply_not_wired", e.ToString());
        using var e2 = new StringWriter();
        Assert.Equal(UpdateCommitRelease.Failed, UpdateCommitRelease.RunRelease(["update-release", "--state-dir", abs, "--operator", "x"], new StringWriter(), e2, null));
        Assert.Contains("update_apply_not_wired", e2.ToString());
        Assert.DoesNotContain(UpdateCommitRelease.CommitName, UpdateApplyCommands.Commands);
    }

    // ---------------------------------------------------------------- fail closed

    [Fact]
    public async Task A_stop_inside_the_point_of_no_return_is_ambiguous_and_never_rolls_back_automatically()
    {
        var r = NewRig();
        r.Audit.OnWrite = code => { if (code == UpdateAuditEvents.UpdateApplied) throw new PowerLoss(); };
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r).RunAsync(Ctx(r)));
        r.Audit.OnWrite = null;
        var before = r.Ops.Log.Count(l => l == "rename");
        using var o = new StringWriter(); using var e = new StringWriter();
        var code = UpdateApplyCommands.Run(["update-rollback", "--state-dir", r.State, "--install-dir", r.Install], o, e, r.Ports());
        Assert.Equal(UpdateApplyCommands.Failed, code);
        Assert.Contains("point_of_no_return_ambiguous", e.ToString());
        Assert.Equal(before, r.Ops.Log.Count(l => l == "rename"));          // nothing was renamed
        Assert.All(FakeOps.All, t => Assert.Equal("migrated", r.Ops.Dbs[t.LiveName].Data));
        Assert.False(r.Ops.Roles["rt_sys"].Login);                          // still blocked: the operator decides
    }

    [Fact]
    public async Task After_the_point_of_no_return_a_failed_reopen_is_forward_only_and_the_rollback_is_not_offered()
    {
        var r = NewRig();
        var reopened = false;
        r.Audit.OnWrite = code => { if (code == UpdateAuditEvents.UpdateApplied) reopened = true; };
        r.Ops.OnCall = op => { if (reopened && op == "set-role") throw new UpdateApplyException(UpdateDbCodes.ReopenFailed); };
        Assert.Equal(UpdateRunResult.ForwardFailed, await Engine(r).RunAsync(Ctx(r)));
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(["update-rollback", "--state-dir", r.State, "--install-dir", r.Install], o, e, r.Ports()));
        Assert.Contains("rollback_not_offered", e.ToString());
        Assert.DoesNotContain("rename", r.Ops.Log);
        Assert.All(FakeOps.All, t => Assert.Equal("migrated", r.Ops.Dbs[t.LiveName].Data));
    }

    [Fact]
    public async Task A_rename_that_would_overwrite_a_retained_database_stops_the_rollback_and_leaves_the_roles_blocked()
    {
        var r = NewRig(); r.Migrator.FailTag = "system";
        r.Ops.Dbs[UpdateDbNaming.RetainedName(r.Id, "sysdb")] = new("foreign", []);       // the retained name is taken by something that is not ours
        Assert.Equal(UpdateRunResult.RollbackFailed, await Engine(r).RunAsync(Ctx(r)));
        Assert.Equal("foreign", r.Ops.Dbs[UpdateDbNaming.RetainedName(r.Id, "sysdb")].Data);   // never overwritten
        Assert.Equal("migrated", r.Ops.Dbs["sysdb"].Data);                                      // live untouched
        Assert.False(r.Ops.Roles["rt_sys"].Login);                                                // quiesce was NOT compensated
        Assert.Equal(UpdateOutcome.RollbackFailed, new UpdateApplyJournal(r.State).Observe().Outcome);
    }

    [Fact]
    public async Task Grants_that_differ_after_the_rename_back_stop_the_rollback_with_rollback_grants_failed_and_the_roles_stay_blocked()
    {
        var r = NewRig(); r.Migrator.FailTag = "system"; r.Ops.CorruptRestoredFacts = true;
        Assert.Equal(UpdateRunResult.RollbackFailed, await Engine(r).RunAsync(Ctx(r)));
        Assert.Contains(UpdateDbCodes.RollbackGrantsFailed, File.ReadAllText(Path.Combine(r.State, UpdateApplyJournal.FileName)));
        Assert.False(r.Ops.Roles["rt_sys"].Login || r.Ops.Roles["rt_c1"].Login);
    }

    [Fact]
    public async Task A_tampered_role_snapshot_file_is_refused_and_nothing_is_restored_from_it()
    {
        var r = NewRig(); r.Migrator.FailTag = "system";
        // tamper after the snapshot was journaled: the compensation of the quiesce step refuses (role_snapshot_invalid) instead of restoring attributes from a changed file
        r.Ops.OnCall = op => { if (op == "create-copy") File.WriteAllText(Path.Combine(r.State, UpdateRoleSnapshotFile.NameFor(r.Id)), "[]"); };
        var result = await Engine(r).RunAsync(Ctx(r));
        Assert.Equal(UpdateRunResult.RollbackFailed, result);
        Assert.Contains(UpdateDbCodes.RoleSnapshotInvalid, File.ReadAllText(Path.Combine(r.State, UpdateApplyJournal.FileName)));
    }

    // ---------------------------------------------------------------- approval gate and audit through the command

    private string TrustFile()
    {
        var f = Path.Combine(root, $"trust{++counter}.json");
        File.WriteAllBytes(f, JsonSerializer.SerializeToUtf8Bytes(new { version = 1, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "active" } } }, Json));
        return f;
    }

    private string[] ApplyArgs(Rig r) => ["update-apply", r.Package, "--trust", TrustFile(), "--state-dir", r.State, "--install-dir", r.Install, "--platform", "win-x64"];

    [Fact]
    public void A_refused_approval_changes_nothing_audits_the_refusal_and_never_starts_the_engine()
    {
        var r = NewRig(); r.Gate = new FakeGate("not_approved");
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(ApplyArgs(r), o, e, r.Ports()));
        Assert.Contains("not_approved", e.ToString());
        Assert.Empty(r.Ops.Log);                                                      // no database call at all
        Assert.False(File.Exists(Path.Combine(r.State, UpdateApplyJournal.FileName)));
        Assert.False(File.Exists(Path.Combine(r.State, UpdateFileSteps.MarkerName)));
        Assert.Equal(0, r.Backup.Runs);
        Assert.Equal([UpdateAuditEvents.UpdateRefused], r.Audit.Events.Select(x => x.Code));
        Assert.Equal("1.1.0", UpdateActivePointer.Read(r.Install));
    }

    [Theory]
    [InlineData("approval_required")] [InlineData("payload_mismatch")] [InlineData("already_executed")] [InlineData("executor_is_approver")] [InlineData("expired")] [InlineData("operator_mfa_invalid")]
    public void Every_refusal_code_of_the_gate_is_printed_and_stops_the_command_before_any_change(string code)
    {
        var r = NewRig(); r.Gate = new RefusingUpdateApprovalGate(code);
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(ApplyArgs(r), o, e, r.Ports()));
        Assert.Contains($"Refused: {code}.", e.ToString());
        Assert.Empty(r.Ops.Log);
        Assert.False(File.Exists(Path.Combine(r.State, UpdateApplyJournal.FileName)));
    }

    [Fact]
    public void The_gate_is_claimed_once_with_the_package_digest_and_platform_and_the_update_then_applies()
    {
        var r = NewRig(); var gate = new FakeGate(); r.Gate = gate;
        using var o = new StringWriter(); using var e = new StringWriter();
        var code = UpdateApplyCommands.Run(ApplyArgs(r), o, e, r.Ports());
        Assert.True(code == UpdateApplyCommands.Ok, e.ToString());
        var call = Assert.Single(gate.Calls);
        Assert.Equal(UpdateApprovalPayload.PackageSha256(r.Package), call.PackageSha256);
        Assert.Equal("win-x64", call.Platform);
        Assert.Equal("1.2.0", UpdateActivePointer.Read(r.Install));
    }

    [Fact]
    public void A_package_that_does_not_verify_or_a_leftover_journal_never_burns_the_approval()
    {
        var r = NewRig(); var gate = new FakeGate(); r.Gate = gate;
        var broken = Path.Combine(root, "broken.hup"); File.WriteAllBytes(broken, [1, 2, 3]);
        var args = ApplyArgs(r); args[1] = broken;
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(args, o, e, r.Ports()));
        Assert.Empty(gate.Calls);
        // a journal left by an earlier run
        new UpdateApplyJournal(r.State).Append("begin", UpdateJournalPhase.Begin, "id=x");
        using var o2 = new StringWriter(); using var e2 = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(ApplyArgs(r), o2, e2, r.Ports()));
        Assert.Contains("update_journal_exists", e2.ToString());
        Assert.Empty(gate.Calls);
    }

    [Fact]
    public void A_rolled_back_update_writes_UpdateRolledBack_after_the_settled_state_and_an_early_failure_writes_UpdateRefused()
    {
        var r = NewRig(); r.Gate = new FakeGate(); r.Migrator.FailTag = "11111111111111111111111111111111";
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(ApplyArgs(r), o, e, r.Ports()));
        Assert.Equal([UpdateAuditEvents.UpdateStarted, UpdateAuditEvents.UpdateRolledBack], r.Audit.Events.Select(x => x.Code));
        Assert.Contains("step=migrate-11111111111111111111111111111111;code=migration_failed", r.Audit.Events[1].Detail);

        var r2 = NewRig(); r2.Gate = new FakeGate(); r2.Ops.Sessions = 2;
        using var o2 = new StringWriter(); using var e2 = new StringWriter();
        UpdateApplyCommands.Run(ApplyArgs(r2), o2, e2, r2.Ports());
        Assert.Equal([UpdateAuditEvents.UpdateRefused], r2.Audit.Events.Select(x => x.Code));
    }

    [Fact]
    public void A_failure_to_write_the_outcome_event_is_reported_as_a_code_and_does_not_change_the_settled_state()
    {
        var r = NewRig(); r.Gate = new FakeGate(); r.Migrator.FailTag = "system"; r.Audit.FailOnCode = UpdateAuditEvents.UpdateRolledBack;
        using var o = new StringWriter(); using var e = new StringWriter();
        UpdateApplyCommands.Run(ApplyArgs(r), o, e, r.Ports());
        Assert.Contains("audit_write_failed", e.ToString());
        Assert.DoesNotContain("audit unavailable", e.ToString());
        AssertRestored(r);
    }

    [Fact]
    public async Task The_rollback_command_writes_the_rolled_back_event()
    {
        var r = NewRig(); r.Migrator.FailTag = "system";
        r.Ops.CrashAtCall = 40;                                             // a crash inside the first rollback
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r).RunAsync(Ctx(r)));
        r.Ops.CrashAtCall = 0;
        using var o = new StringWriter(); using var e = new StringWriter();
        UpdateApplyCommands.Run(["update-rollback", "--state-dir", r.State, "--install-dir", r.Install], o, e, r.Ports());
        Assert.Contains(r.Audit.Events, x => x.Code == UpdateAuditEvents.UpdateRolledBack);
        AssertRestored(r);
    }

    [Fact]
    public void A_rollback_that_itself_fails_during_update_apply_is_audited_with_step_and_code_and_never_as_rolled_back()
    {
        var r = NewRig(); r.Gate = new FakeGate(); r.Migrator.FailTag = "system"; r.Ops.CorruptRestoredFacts = true;
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(ApplyArgs(r), o, e, r.Ports()));
        Assert.Equal([UpdateAuditEvents.UpdateStarted, UpdateAuditEvents.UpdateRollbackFailed], r.Audit.Events.Select(x => x.Code));
        var detail = r.Audit.Events[1].Detail;
        var begin = new UpdateApplyJournal(r.State).Read().Records[0].Detail.Split(';')[0];
        Assert.StartsWith(begin + ";step=", detail);
        Assert.Contains($"code={UpdateDbCodes.RollbackGrantsFailed}", detail);
        Assert.DoesNotContain("password", detail, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(r.State, detail);
    }

    [Fact]
    public async Task A_rollback_failure_in_the_update_rollback_command_is_audited_and_an_audit_outage_does_not_change_the_settled_state()
    {
        var r = NewRig(); r.Migrator.FailTag = "system"; r.Ops.CorruptRestoredFacts = true;
        Assert.Equal(UpdateRunResult.RollbackFailed, await Engine(r).RunAsync(Ctx(r)));
        Assert.DoesNotContain(r.Audit.Events, x => x.Code == UpdateAuditEvents.UpdateRollbackFailed);   // the engine itself never audits
        r.Audit.FailOnCode = UpdateAuditEvents.UpdateRollbackFailed;
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(["update-rollback", "--state-dir", r.State, "--install-dir", r.Install], o, e, r.Ports()));
        Assert.Contains("audit_write_failed", e.ToString());
        Assert.Equal(UpdateOutcome.RollbackFailed, new UpdateApplyJournal(r.State).Observe().Outcome);
        Assert.False(r.Ops.Roles["rt_sys"].Login || r.Ops.Roles["rt_c1"].Login);      // roles stay blocked
        r.Audit.FailOnCode = null;
        UpdateApplyCommands.Run(["update-rollback", "--state-dir", r.State, "--install-dir", r.Install], new StringWriter(), new StringWriter(), r.Ports());
        Assert.Contains(r.Audit.Events, x => x.Code == UpdateAuditEvents.UpdateRollbackFailed && x.Detail.Contains($"code={UpdateDbCodes.RollbackGrantsFailed}"));
    }

    [Fact]
    public void The_rollback_failed_event_code_is_in_the_free_range_and_distinct()
    {
        Assert.Equal(2036, UpdateAuditEvents.UpdateRollbackFailed);
        Assert.True(UpdateAuditEvents.IsUpdateEvent(UpdateAuditEvents.UpdateRollbackFailed));
        short[] used = [UpdateAuditEvents.UpdateStarted, UpdateAuditEvents.UpdateApplied, UpdateAuditEvents.UpdateRolledBack, UpdateAuditEvents.UpdateCommitted, UpdateAuditEvents.UpdateReleased, UpdateAuditEvents.UpdateRefused];
        Assert.DoesNotContain(UpdateAuditEvents.UpdateRollbackFailed, used);
    }

    // ---------------------------------------------------------------- pins

    [Fact]
    public async Task The_real_ports_cannot_be_built_without_the_approval_gate_or_the_audit_writer()
    {
        var r = NewRig();
        await Assert.ThrowsAsync<ArgumentNullException>(() => UpdateDatabasePorts.CreateAsync(r.Ops, r.Migrator, r.Backup, r.Audit, null!, new UpdateWindowLockHolder(new NoLocks()), new NoFacts(), new UpdateTrialPorts(null!, null!, null!), new NoProofs()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => UpdateDatabasePorts.CreateAsync(r.Ops, r.Migrator, r.Backup, null!, new FakeGate(), new UpdateWindowLockHolder(new NoLocks()), new NoFacts(), new UpdateTrialPorts(null!, null!, null!), new NoProofs()));
        var ports = await UpdateDatabasePorts.CreateAsync(r.Ops, r.Migrator, r.Backup, r.Audit, new FakeGate(), new UpdateWindowLockHolder(new NoLocks()), new NoFacts(), new UpdateTrialPorts(null!, null!, null!), new NoProofs());
        Assert.NotNull(ports.Approval); Assert.NotNull(ports.Audit);
        var names = ports.Plan().Select(s => s.Name).ToList();
        // C04: the window lock steps are FIRST (before the marker) and LAST (after reopen) because CreateAsync requires the holder
        Assert.Equal(["window-locks-acquire", "open-marker", "stage", "preflight-rerun", "quiesce", "audit-started", "trial-migration", "pre-update-backup", "copy-system", "copy-11111111111111111111111111111111", "copy-22222222222222222222222222222222", "install", "switch",
            "migrate-system", "migrate-11111111111111111111111111111111", "migrate-22222222222222222222222222222222", "health-check", "applied-marker", "reopen", "window-locks-release"], names);
        await Assert.ThrowsAsync<ArgumentNullException>(() => UpdateDatabasePorts.CreateAsync(r.Ops, r.Migrator, r.Backup, r.Audit, new FakeGate(), null!, new NoFacts(), new UpdateTrialPorts(null!, null!, null!), new NoProofs()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => UpdateDatabasePorts.CreateAsync(r.Ops, r.Migrator, r.Backup, r.Audit, new FakeGate(), new UpdateWindowLockHolder(new NoLocks()), null!, new UpdateTrialPorts(null!, null!, null!), new NoProofs()));   // C06: the preflight facts are REQUIRED (the re-run cannot be left out)
        await Assert.ThrowsAsync<ArgumentNullException>(() => UpdateDatabasePorts.CreateAsync(r.Ops, r.Migrator, r.Backup, r.Audit, new FakeGate(), new UpdateWindowLockHolder(new NoLocks()), new NoFacts(), null!, new NoProofs()));        // C08: the trial ports are REQUIRED
        await Assert.ThrowsAsync<ArgumentNullException>(() => UpdateDatabasePorts.CreateAsync(r.Ops, r.Migrator, r.Backup, r.Audit, new FakeGate(), new UpdateWindowLockHolder(new NoLocks()), new NoFacts(), new UpdateTrialPorts(null!, null!, null!), null!));   // C10: the health proofs are REQUIRED
    }

    [Fact]
    public void The_wired_update_is_inert_by_default_and_the_switch_is_refused_while_prerequisites_are_unbuilt()
    {
        Assert.Equal((false, (string?)null), UpdateApplyReadiness.Decide(null));
        Assert.Equal((false, (string?)null), UpdateApplyReadiness.Decide(""));
        Assert.Equal((false, (string?)null), UpdateApplyReadiness.Decide("false"));
        Assert.Equal((false, (string?)null), UpdateApplyReadiness.Decide("TRUE"));            // only the exact text asks for it
        var asked = UpdateApplyReadiness.Decide("true");
        Assert.False(asked.Wire);
        Assert.Equal("update_apply_prerequisites_unbuilt", asked.RefusalCode);               // M-4: refused with the list while anything is unbuilt
        // the list is pinned: an item leaves it only in the change that builds it (and updates this test and docs/PHASE-4.4.md)
        Assert.Equal(["trial_migration_on_copies", "run_retention_restore_provisioning_locks", "full_health_check",
            "runtime_grants_after_migration"], UpdateApplyReadiness.UnbuiltPrerequisites);
        // and the tool calls it before wiring anything: the default path passes null ports
        var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs")).Replace("\r\n", "\n");
        Assert.Contains("UpdateApplyReadiness.Decide(configuration[UpdateApplyReadiness.SwitchName])", source);
        Assert.Contains("!updateWired)\n    return Hasm.Infrastructure.Updates.UpdateApplyCommands.Run(args, Console.Out, Console.Error, ports: null);", source);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(source, @"UpdateDatabasePorts\.CreateAsync\("));
    }

    [Fact]
    public async Task Database_steps_without_an_approval_gate_are_refused_L2()
    {
        var r = NewRig(); r.Gate = null;
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(ApplyArgs(r), o, e, r.Ports()));
        Assert.Contains("approval_required", e.ToString());
        Assert.Empty(r.Ops.Log);
        await Task.CompletedTask;
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    [Fact]
    public void Database_names_of_copies_and_retained_databases_are_valid_distinct_and_deterministic()
    {
        var id = Guid.NewGuid().ToString("N");
        var copy = UpdateDbNaming.CopyName(id, "d0123456789abcdef0123456789abcdef"); var retained = UpdateDbNaming.RetainedName(id, "d0123456789abcdef0123456789abcdef");
        Assert.True(Hasm.Infrastructure.Naming.PhysicalIdentifier.IsValid(copy)); Assert.True(Hasm.Infrastructure.Naming.PhysicalIdentifier.IsValid(retained));
        Assert.NotEqual(copy, retained);
        Assert.Equal(copy, UpdateDbNaming.CopyName(id, "d0123456789abcdef0123456789abcdef"));
        Assert.NotEqual(copy, UpdateDbNaming.CopyName(id, "d0123456789abcdef0123456789abcdeg"));
        Assert.NotEqual(copy, UpdateDbNaming.CopyName(Guid.NewGuid().ToString("N"), "d0123456789abcdef0123456789abcdef"));
        Assert.Throws<UpdateApplyException>(() => UpdateDbNaming.CopyName("../x", "d0"));
    }

    [Fact]
    public void The_approval_payload_is_bound_to_the_package_and_the_platform_and_the_operation_is_wired()
    {
        var sha = new string('a', 64);
        var p = UpdateApprovalPayload.For(sha, "win-x64");
        Assert.Equal($"{{\"kind\":\"update-apply\",\"package\":\"{sha}\",\"platform\":\"win-x64\"}}", p.Json);
        Assert.NotEqual(p.Hash, UpdateApprovalPayload.For(new string('b', 64), "win-x64").Hash);
        Assert.NotEqual(p.Hash, UpdateApprovalPayload.For(sha, "linux-x64").Hash);
        Assert.Throws<ArgumentException>(() => UpdateApprovalPayload.For("ABC", "win-x64"));
        Assert.Throws<ArgumentException>(() => UpdateApprovalPayload.For(sha, "../x"));
        Assert.True(ApprovalOperationPolicy.For(ApprovalOperation.UpdateApply).Wired);
    }

    // ---------------------------------------------------------------- review H-2, M-1, M-2

    [Fact]
    public async Task H2_after_a_power_loss_between_the_two_renames_of_the_system_database_the_rollback_still_reaches_the_engine_from_the_journaled_targets()
    {
        var r = NewRig(); r.Migrator.FailTag = "system";
        var renames = 0;
        r.Ops.OnCall = op => { if (op == "rename" && ++renames == 2) throw new PowerLoss(); };
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r).RunAsync(Ctx(r)));
        r.Ops.OnCall = null;
        Assert.False(r.Ops.Dbs.ContainsKey("sysdb"));                                         // no database under the system name
        await Assert.ThrowsAsync<UpdateApplyException>(() => r.Ops.ListTargetsAsync(default));  // the live read really fails now (the registry is unreadable)
        // the real composition path: targets come from the journal, not from the live registry
        var ports = await UpdateDatabasePorts.CreateAsync(r.Ops, r.Migrator, r.Backup, r.Audit, new FakeGate(), new UpdateWindowLockHolder(new NoLocks()), new NoFacts(), new UpdateTrialPorts(null!, null!, null!), new NoProofs(), default, r.State);
        using var o = new StringWriter(); using var e = new StringWriter();
        UpdateApplyCommands.Run(["update-rollback", "--state-dir", r.State, "--install-dir", r.Install], o, e, ports);
        Assert.Contains("rolled back", e.ToString());
        AssertRestored(r);
        // without the journaled list the factory could not even have been built from the live read
        var r2 = NewRig();
        r2.Ops.Dbs.Remove("sysdb");
        await Assert.ThrowsAsync<UpdateApplyException>(() => UpdateDatabasePorts.CreateAsync(r2.Ops, r2.Migrator, r2.Backup, r2.Audit, new FakeGate(), new UpdateWindowLockHolder(new NoLocks()), new NoFacts(), new UpdateTrialPorts(null!, null!, null!), new NoProofs()));
        Assert.Empty(UpdateDatabasePorts.JournaledTargets(r2.State));                         // an update that never reached quiesce has no targets and no database intents
    }

    [Fact]
    public async Task H2_a_tampered_or_missing_target_file_is_refused()
    {
        var r = NewRig(); r.Migrator.FailTag = "system"; r.Ops.CrashAtCall = 60;
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r).RunAsync(Ctx(r)));
        File.WriteAllText(Path.Combine(r.State, UpdateTargetsFile.NameFor(r.Id)), "[]");
        var ex = Assert.Throws<UpdateApplyException>(() => UpdateDatabasePorts.JournaledTargets(r.State));
        Assert.Equal(UpdateDbCodes.TargetsUnreadable, ex.Code);
    }

    [Fact]
    public async Task M1_a_crash_inside_the_company_copy_never_leaves_the_company_unreachable_after_the_rollback()
    {
        var r = NewRig();
        r.Ops.OnCall = op => { if (op == "copy-window") throw new PowerLoss(); };            // live comp1 has ALLOW_CONNECTIONS false here
        Assert.Equal(UpdateRunResult.Stopped, await Engine(r).RunAsync(Ctx(r)));
        Assert.False(r.Ops.Dbs["comp1"].Allow);
        r.Ops.OnCall = null;
        await ResumeUntilSettled(r);
        Assert.True(r.Ops.Dbs["comp1"].Allow);
        AssertRestored(r);
    }

    [Fact]
    public void M2_the_approved_bytes_are_the_applied_bytes_even_when_the_original_package_is_swapped_after_the_claim()
    {
        var r = NewRig();
        var original = File.ReadAllBytes(r.Package);
        var gate = new SwapGate(r.Package);
        r.Gate = gate;
        using var o = new StringWriter(); using var e = new StringWriter();
        var code = UpdateApplyCommands.Run(ApplyArgs(r), o, e, r.Ports());
        Assert.True(code == UpdateApplyCommands.Ok, e.ToString());                           // the private copy was applied, not the swapped file
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(original)), gate.Claimed!.PackageSha256);    // the approval digest is the digest of the copied bytes
        Assert.NotEqual(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(r.Package))), gate.Claimed.PackageSha256);
        Assert.Empty(Directory.GetFiles(r.State, "update-package-*"));                       // the private copy is removed afterwards
    }

    private sealed class SwapGate(string path) : IUpdateApprovalGate
    {
        public UpdateApprovalContext? Claimed;
        public Task<string?> ClaimAsync(UpdateApprovalContext context, CancellationToken ct) { Claimed = context; File.WriteAllBytes(path, [9, 9, 9]); return Task.FromResult<string?>(null); }
    }

    [Fact]
    public async Task L1_with_no_copy_left_the_live_database_must_be_the_one_this_update_restored()
    {
        var r = NewRig(); r.Migrator.FailTag = "system";
        // the copy vanishes by an outside action while the migrated database is live: the rollback must not report success over it
        r.Migrator.OnMigrate = () => r.Ops.Dbs.Remove(UpdateDbNaming.CopyName(r.Id, "sysdb"));
        Assert.Equal(UpdateRunResult.RollbackFailed, await Engine(r).RunAsync(Ctx(r)));
        Assert.Equal("migrated", r.Ops.Dbs["sysdb"].Data);
    }

    [Fact]
    public void A_diagnostic_keeps_the_stable_code_and_shows_the_cause_without_a_secret()
    {
        var inner = new InvalidOperationException("boom");
        var e = new UpdateApplyException(UpdateDbCodes.CopyFailed, "op=ReadGrantFactsAsync/class; type=PostgresException; sqlstate=42883", inner);
        Assert.Equal(UpdateDbCodes.CopyFailed, e.Code);                                  // what the tool prints and the journal records is unchanged
        Assert.Contains("sqlstate=42883", e.Message);
        Assert.Same(inner, e.InnerException);
        Assert.Equal("The update could not be applied.", new UpdateApplyException("x").Message);
    }

    // ---------------------------------------------------------------- command line and review follow-ups

    [Fact]
    public void The_approval_arguments_and_backup_root_belong_to_update_apply_only_and_the_platform_is_one_path_segment()
    {
        var st = Path.Combine(root, "st"); var inst = Path.Combine(root, "inst"); var pkg = Path.Combine(root, "p.hup"); var trust = Path.Combine(root, "t.json"); var bk = Path.Combine(root, "bk");
        var id = Guid.NewGuid().ToString("D");
        string[] apply(params string[] extra) => ["update-apply", pkg, "--trust", trust, "--state-dir", st, "--install-dir", inst, "--platform", "win-x64", .. extra];
        Assert.True(UpdateApplyCommands.IsValid(apply("--operator", "admin", "--approval", id, "--backup-root", bk)));
        var named = UpdateApplyCommands.ApprovalArguments(apply("--operator", "admin", "--approval", id, "--backup-root", bk));
        Assert.Equal(("admin", Guid.Parse(id)), named);
        Assert.Equal(bk, UpdateApplyCommands.BackupRootOf(apply("--backup-root", bk)));
        Assert.Null(UpdateApplyCommands.ApprovalArguments(apply()));
        Assert.False(UpdateApplyCommands.IsValid(apply("--approval", "not-a-guid")));
        Assert.False(UpdateApplyCommands.IsValid(apply("--approval", Guid.Empty.ToString())));
        Assert.False(UpdateApplyCommands.IsValid(apply("--backup-root", "relative/path")));
        Assert.False(UpdateApplyCommands.IsValid(apply("--operator", "a", "--operator", "b")));
        Assert.False(UpdateApplyCommands.IsValid(["update-rollback", "--state-dir", st, "--install-dir", inst, "--operator", "admin"]));
        Assert.False(UpdateApplyCommands.IsValid(["update-status", "--state-dir", st, "--approval", id]));
        foreach (var bad in new[] { "../x", "a/b", "a\\b", "..", ".", "", new string('a', 33), "win x64" })
            Assert.False(UpdateApplyCommands.IsValid(["update-apply", pkg, "--trust", trust, "--state-dir", st, "--install-dir", inst, "--platform", bad]), "platform accepted: " + bad);
        Assert.True(UpdateApplyCommands.IsSafePlatform("win-x64") && UpdateApplyCommands.IsSafePlatform("linux_arm64.v2"));
    }

    [Fact]
    public async Task L7_a_version_folder_created_by_someone_else_after_the_intent_is_never_deleted_by_the_compensation()
    {
        var r = NewRig();
        var ctx = Ctx(r);
        var stage = UpdateFileSteps.Stage();
        ctx.Journal = new UpdateApplyJournal(r.State);
        await stage.ExecuteAsync(ctx, default);
        var install = UpdateFileSteps.InstallSideBySide();
        var intent = install.Intent(ctx);                                                     // existed=0 recorded NOW
        Assert.StartsWith("existed=0", intent);
        var foreign = Path.Combine(r.Install, "versions", "1.2.0"); Directory.CreateDirectory(foreign); File.WriteAllText(Path.Combine(foreign, "theirs.txt"), "keep");
        await Assert.ThrowsAsync<UpdateApplyException>(() => install.ExecuteAsync(ctx, default));   // version_dir_exists
        await install.CompensateAsync(ctx, intent, default);
        Assert.True(File.Exists(Path.Combine(foreign, "theirs.txt")));                           // not ours: it carries no marker of this update
        // and our own folder IS removed
        Directory.Delete(foreign, true);
        await install.ExecuteAsync(ctx, default);
        Assert.True(File.Exists(Path.Combine(foreign, UpdateFileSteps.InstallOwnerMarker)));
        await install.CompensateAsync(ctx, intent, default);
        Assert.False(Directory.Exists(foreign));
    }
}
