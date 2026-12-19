using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Installer.Transaction;

/// <summary>
/// Q-L20 (recovered from the LW-M12 installer branch 2521a5fe9 as an explicit integration, reconciled with the integrated C22/C25 code): the install transaction, over injectable ports, so every ordering and rollback rule is tested on Linux. INERT: nothing registers or starts it; the OS adapters (real ACLs, service control, handle-based file system) are NOT VERIFIED on Windows.
/// Order (design section 4): preflight (read-only) -> data root -> area directories (create-new, planned ACL applied, <see cref="ExistingFolderGate.VerifyCreated"/>) -> program root (create-new, ACL, read-back) -> program files (only after the ACLs are verified)
/// -> listed paths (licence placement directory, settings file) -> service registration -> journal entry -> the three preserved-set markers LAST (commit point) -> read-only post-check.
/// Every mutation is first decided by <see cref="PreservationRules.Decide"/>; a refusal aborts. A failure at ANY step rolls back in reverse order, removing only what THIS run created (files and empty directories, the <see cref="InstallOperation.FailedInstallRollback"/> rules),
/// unregistering a service this run registered and appending a rollback entry to the journal. A directory that existed before the run is never re-permissioned. Upgrade and repair replace program files only (previous content restored on failure), never write
/// into a preserved area and append one journal entry. No key material, credential or licence entitlement is ever created; no input authorises removal of data.
/// </summary>
public sealed class InstallTransaction(InstallPorts ports)
{
    public const string ServiceBinary = "Hasm.Api.exe";
    public const int MaxProgramFiles = 20000;
    public const int MaxProgramFileBytes = 64 * 1024 * 1024;

    public InstallResult Apply(InstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Locked(request, "apply", () => new Steps(ports, request).Go());
    }

    internal static string Sha(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b));

    /// <summary>The hash of the intent record of a request: what the journal holds BEFORE the first mutation (the chain stores payload hashes only, so a recovery proves the pending intent by recomputing it from the same request).</summary>
    internal static string IntentPayloadSha(InstallRequest r) => Sha(Encoding.UTF8.GetBytes(Manifest("intent", r)));

    internal static string Manifest(string kind, InstallRequest r)
        {
        var manifest = new StringBuilder().Append("kind=").Append(kind).Append(";op=").Append(r.Operation).Append(";version=").Append(r.ProgramVersion).Append(";set=").Append(r.SetId.ToString("D")).Append(";files=");
        foreach (var f in r.ProgramFiles.OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)) manifest.Append(f.RelativePath.ToLowerInvariant()).Append(':').Append(Sha(f.Content)).Append(',');
        return manifest.ToString();
    }

    /// <summary>
    /// Q-L30 (review M1 of Q-C5, write-ahead): recovers a FRESH install that stopped after its intent entry and before its closing entry (a crash or power loss; a clean failure closes itself with a rollback entry). The pending intent
    /// is proven by recomputing it from the SAME request (the chain stores payload hashes). Only what the request proves is removed: program files whose content hash equals the request's file, the listed empty program folders,
    /// the program root when empty, and the service when its registration equals this layout's. The preserved areas are NEVER touched (they stay in place and are named). Then a closing entry is appended. Upgrade and repair
    /// are not recovered here: they are rolled forward by repeating the operation (previous content is not stored, so a rollback is impossible after a crash; see the Q-L30 status note).
    /// </summary>
    public InstallResult Recover(InstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Locked(request, "recover", () => new Steps(ports, request).Recover());
    }

    /// <summary>Runs the transaction under the cross-process lock (Q-L32): a second Apply or Recover while one runs is refused with <c>install_in_progress</c> before it reads or changes anything; a lock that cannot be established refuses with <c>install_lock_unavailable</c>.</summary>
    private InstallResult Locked(InstallRequest request, string what, Func<InstallResult> run)
    {
        if (ports.Lock is null) return run();
        InstallLockAttempt attempt;
        try { attempt = ports.Lock.TryAcquire(); } catch (Exception) { attempt = new InstallLockAttempt(null, false); }
        if (attempt.Held is null) return new InstallResult(false, attempt.Busy ? "install_in_progress" : "install_lock_unavailable", "lock", false, [], null);
        using (attempt.Held) return run();
    }

    private sealed class StepFailure(string code) : Exception(code) { public string Code { get; } = code; }

    private sealed class Steps(InstallPorts p, InstallRequest r)
    {
        private readonly InstallLayout _l = r.Layout;
        private readonly List<(string Path, bool IsDirectory)> _created = [];
        private readonly List<(string Path, byte[] Previous)> _overwritten = [];
        private readonly List<string> _problems = [];
        private bool _serviceRegistered;
        private bool _stoppedByThisRun;            // upgrade/repair stopped a running service: it is started again on success AND on rollback (review M2)
        private bool _configureAttempted;
        private ServiceSpec? _previousSpec;        // the registration before Configure: restored on rollback (review M2)
        private string _step = "validate";
        private InstallJournalEntry? _head;
        private bool _intentAppended;               // write-ahead (Q-L30, review M1 of Q-C5): from here on every outcome appends a closing journal entry

        private static readonly LayoutArea[] MarkerAreas = [LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data];
        private static readonly LayoutArea[] AreaDirs = [LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs];

        public InstallResult Go()
        {
            try
            {
                var plan = Preflight();
                if (plan.AlreadyInstalled) return Done("already_installed");
                AppendIntent();
                return r.Operation == InstallOperation.FreshInstall ? Fresh(plan) : Replace(plan);
            }
            catch (StepFailure f) { return Rollback(f.Code); }
            catch (Exception) { return Rollback("port_exception"); }
        }

        private InstallResult Done(string code) => new(true, code, _step, false, [], _head);

        private sealed record Plan(Dictionary<LayoutArea, string> Gate, bool DataRootExists, bool AlreadyInstalled, IReadOnlyList<(string Rel, string Path, byte[] Content)> Files, IReadOnlyList<string> Dirs);

        private static string Sha(byte[] b) => InstallTransaction.Sha(b);
        private static string Sha(string s) => Sha(Encoding.UTF8.GetBytes(s));

        // ---------- preflight (read-only) ----------
        private Plan Preflight()
        {
            _step = "preflight";
            if (r.Operation is not (InstallOperation.FreshInstall or InstallOperation.Upgrade or InstallOperation.Repair)) throw new StepFailure("operation_not_supported");
            if (r.SetId == Guid.Empty) throw new StepFailure("set_id_invalid");
            if (string.IsNullOrWhiteSpace(r.ProgramVersion) || r.ProgramVersion.Length > 64 || r.ProgramVersion.Any(char.IsControl)) throw new StepFailure("program_version_invalid");
            if (r.Operation == InstallOperation.FreshInstall)
            {
                // the settings step is written by the C22 InstallConfigurator only; here it is refused EARLY (read-only: the E3 gate and the pure builder) so a bad request changes nothing
                if (r.Settings is null) throw new StepFailure("settings_required");
                if (InstallConfigurator.GateCode(r.Preflight) is { } gateCode) throw new StepFailure(gateCode);
                if (InstallSettingsBuilder.Build(_l, r.Settings) is { Code: { } built }) throw new StepFailure(built);
            }

            var (files, dirs) = ValidateFiles();
            var gate = new Dictionary<LayoutArea, string>();
            var journal = p.Journal.Entries() ?? throw new StepFailure("journal_unreadable");
            if (r.Operation == InstallOperation.FreshInstall && journal.Count > 0 && journal[^1].PayloadSha256 == InstallTransaction.IntentPayloadSha(r)) throw new StepFailure("interrupted_intent_pending");      // an earlier run of THIS request stopped after its intent and before its closing entry: Recover first
            foreach (var area in new[] { LayoutArea.DataRoot, LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs })
            {
                var verdict = ExistingFolderGate.Check(area, _l, p.Files, p.Acls, EvidenceFor(area, journal));
                if (!verdict.Proceed) throw new StepFailure("preflight_" + verdict.Code);
                gate[area] = verdict.Code;
            }
            var adopted = MarkerAreas.Count(a => gate[a] == "existing_adopt_preserved_set");
            if (adopted is not (0 or 3)) throw new StepFailure("preflight_mixed_preserved_set");

            var program = p.Files.Probe(_l.ProgramRoot) ?? throw new StepFailure("facts_unknown");
            if (r.Operation == InstallOperation.FreshInstall)
            {
                var registered = p.Services.Exists(_l.ServiceName);
                if (registered is null) throw new StepFailure("service_state_unknown");
                if (program.Exists && adopted == 3 && registered == true && program is { IsDirectory: true, IsReparsePoint: false, IsEmptyDirectory: false }) return new Plan(gate, true, true, files, dirs);
                if (program.Exists) throw new StepFailure("preflight_program_root_exists");
                if (registered == true) throw new StepFailure("preflight_service_exists");
            }
            else
            {
                if (adopted != 3) throw new StepFailure("preflight_preserved_set_required");
                if (!program.Exists || !program.IsDirectory || program.IsReparsePoint) throw new StepFailure("preflight_program_root_missing");
                var exists = p.Services.Exists(_l.ServiceName);
                if (exists != true) throw new StepFailure(exists is null ? "service_state_unknown" : "preflight_service_missing");
            }
            return new Plan(gate, gate[LayoutArea.DataRoot] == "existing_ok", false, files, dirs);
        }

        private (IReadOnlyList<(string Rel, string Path, byte[] Content)> Files, IReadOnlyList<string> Dirs) ValidateFiles()
        {
            if (r.ProgramFiles is null || r.ProgramFiles.Count == 0 || r.ProgramFiles.Count > MaxProgramFiles) throw new StepFailure("program_files_invalid");
            var files = new List<(string, string, byte[])>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var dirs = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in r.ProgramFiles)
            {
                if (f is null || f.Content is null || f.Content.Length > MaxProgramFileBytes || string.IsNullOrEmpty(f.RelativePath) || f.RelativePath.Contains('/') || f.RelativePath.StartsWith('\\')) throw new StepFailure("program_file_invalid");
                var check = WindowsPathRules.Validate(_l.ProgramRoot + "\\" + f.RelativePath);
                if (!check.Ok || !WindowsPathRules.IsSameOrUnderNormalized(_l.ProgramRoot, check.Normalized) || WindowsPathRules.IsSame(_l.ProgramRoot, check.Normalized)) throw new StepFailure("program_file_path_invalid");
                if (!seen.Add(check.Normalized)) throw new StepFailure("program_file_duplicate");
                files.Add((f.RelativePath, check.Normalized, f.Content));
                for (var d = ParentOf(check.Normalized); !WindowsPathRules.IsSame(d, _l.ProgramRoot); d = ParentOf(d)) dirs.Add(d);
            }
            if (!files.Any(f => string.Equals(f.Item1, ServiceBinary, StringComparison.OrdinalIgnoreCase))) throw new StepFailure("service_binary_missing");
            // a file path may not also be needed as a directory
            if (dirs.Any(d => seen.Contains(d))) throw new StepFailure("program_file_path_conflict");
            return (files, [.. dirs.OrderBy(d => d.Length).ThenBy(d => d, StringComparer.OrdinalIgnoreCase)]);
        }

        private static string ParentOf(string path) => path[..path.LastIndexOf('\\')];

        private InstallJournalEvidence? EvidenceFor(LayoutArea area, IReadOnlyList<InstallJournalEntry> journal)
        {
            if (area is not (LayoutArea.Config or LayoutArea.Secrets or LayoutArea.Data)) return null;
            var bytes = p.Files.ReadFile(_l.PathOf(area) + "\\" + PreservedSetMarker.FileName, PreservedSetMarker.MaxBytes);
            var parsed = PreservedSetMarker.Parse(bytes);
            if (!parsed.Ok) return null;
            var from = journal.Where(e => e.Sequence >= parsed.Marker!.JournalSequence).OrderBy(e => e.Sequence).ToList();
            return new InstallJournalEvidence(parsed.Marker!.SetId, from);
        }

        // ---------- decided mutations ----------
        private PathFacts Facts(string path, bool intendedDirectory, bool createdByThisRun, bool exclusive)
        {
            var f = p.Files.Probe(path);
            var ancestor = p.Files.AncestorReparsePoint(path);
            bool? isDir = f is null ? null : f.Exists ? f.IsDirectory : intendedDirectory;
            return new PathFacts(isDir, f is null ? null : f.IsReparsePoint, createdByThisRun, f?.IsEmptyDirectory ?? false, ancestor, exclusive);
        }

        private void Allow(InstallOperation op, PathAction action, string path, PathFacts facts)
        {
            var d = PreservationRules.Decide(_l, op, action, path, facts);
            if (!d.Allowed) throw new StepFailure("refused_" + d.Code);
        }

        private void MakeDirectory(string path)
        {
            Allow(r.Operation, PathAction.Create, path, Facts(path, true, false, true));
            if (p.Files.Probe(path) is { Exists: true }) throw new StepFailure("path_exists");
            if (!p.Files.CreateDirectoryExclusive(path)) throw new StepFailure("create_directory_failed");
            _created.Add((path, true));
        }

        private void MakeFile(string path, byte[] content)
        {
            Allow(r.Operation, PathAction.Create, path, Facts(path, false, false, true));
            if (p.Files.Probe(path) is { Exists: true }) throw new StepFailure("path_exists");
            if (!p.Files.WriteFileExclusive(path, content)) throw new StepFailure("write_file_failed");
            _created.Add((path, false));
        }

        private void ApplyAndVerifyAcl(LayoutArea area)
        {
            var path = _l.PathOf(area);
            if (!p.Acls.Apply(path, AclPlan.For(area, _l))) throw new StepFailure("acl_apply_failed");
            var read = p.Acls.Read(path) ?? throw new StepFailure("acl_unreadable");
            if (!AclPolicy.Evaluate(area, read, _l).Compliant) throw new StepFailure("acl_readback_mismatch");
        }

        private void AppendIntent()
        {
            _step = "intent";
            var entries = p.Journal.Entries() ?? throw new StepFailure("journal_unreadable");
            var entry = InstallJournalChain.Next(entries.Count == 0 ? null : entries[^1], InstallTransaction.IntentPayloadSha(r));
            if (!p.Journal.Append(entry)) throw new StepFailure("journal_append_failed");
            _intentAppended = true;
        }

        private InstallJournalEntry AppendJournal(string kind)
        {
            var entries = p.Journal.Entries() ?? throw new StepFailure("journal_unreadable");
            var entry = InstallJournalChain.Next(entries.Count == 0 ? null : entries[^1], Sha(InstallTransaction.Manifest(kind, r)));
            if (!p.Journal.Append(entry)) throw new StepFailure("journal_append_failed");
            return entry;
        }

        private ServiceSpec Spec() => new(_l.ServiceName, _l.ServiceAccount, _l.ProgramRoot + "\\" + ServiceBinary, _l.LogsDir);

        // ---------- fresh install ----------
        private InstallResult Fresh(Plan plan)
        {
            var adopted = plan.Gate[LayoutArea.Config] == "existing_adopt_preserved_set";
            _step = "data_root";
            if (!plan.DataRootExists)
            {
                MakeDirectory(_l.DataRoot);
                ApplyAndVerifyAcl(LayoutArea.DataRoot);
            }
            var ownedAreas = new List<LayoutArea>();   // areas this run may still write listed paths into (created now or empty)
            foreach (var area in AreaDirs)
            {
                _step = "area_" + area.ToString().ToLowerInvariant();
                var outcome = plan.Gate[area];
                if (outcome == "absent_create")
                {
                    MakeDirectory(_l.PathOf(area));
                    ApplyAndVerifyAcl(area);
                    var verdict = ExistingFolderGate.VerifyCreated(area, _l, p.Files, p.Acls);
                    if (!verdict.Proceed) throw new StepFailure(verdict.Code);
                    ownedAreas.Add(area);
                }
                else if (outcome == "existing_empty_reuse") ownedAreas.Add(area);
            }

            _step = "program_root";
            MakeDirectory(_l.ProgramRoot);
            ApplyAndVerifyAcl(LayoutArea.Program);
            _step = "program_files";
            foreach (var d in plan.Dirs) MakeDirectory(d);
            foreach (var f in plan.Files) MakeFile(f.Path, f.Content);

            _step = "listed_paths";
            if (ownedAreas.Contains(LayoutArea.Config))
            {
                MakeDirectory(_l.ConfigDir + "\\" + InstallerWritablePaths.LicenseDirectoryName);
                var cfg = InstallConfigurator.Apply(_l, r.Settings!, r.Preflight!, p.Config);          // the ONE settings writer (C22): gate, guard, exclusive create, read-back, own-file rollback
                // Only a file the configurator created AND verified is ours to remove on rollback. On failure the configurator has already rolled back its own file; a path it still reports then has UNKNOWN ownership
                // (a foreign file may have appeared between its check and its create): it is never removed here, only named (review M1 of Q-L20).
                if (cfg.Ok) { if (cfg.CreatedPath is not null) _created.Add((cfg.CreatedPath, false)); }
                else
                {
                    if (cfg.CreatedPath is not null) _problems.Add("settings_path_not_removed:" + cfg.CreatedPath);
                    throw new StepFailure(cfg.Code);
                }
            }

            _step = "service";
            if (!p.Services.Register(Spec())) throw new StepFailure("service_register_failed");
            _serviceRegistered = true;

            _step = "journal";
            _head = AppendJournal("install");

            _step = "markers";
            if (!adopted)
                foreach (var area in MarkerAreas)
                    MakeFile(_l.PathOf(area) + "\\" + PreservedSetMarker.FileName, PreservedSetMarker.Create(area, r.SetId, _head.Sequence, _head.HashSha256));   // the commit point: LAST

            _step = "post_check";
            PostCheck();
            return Done("installed");
        }

        private void PostCheck()
        {
            var acls = new Dictionary<LayoutArea, DirectoryAcl>();
            foreach (var a in AclPolicy.RequiredAreas) if (p.Acls.Read(_l.PathOf(a)) is { } acl) acls[a] = acl;
            var ancestors = new Dictionary<string, DirectoryAcl>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in _l.DataRootAncestors) if (p.Acls.Read(path) is { } acl) ancestors[path] = acl;
            if (!AclPolicy.EvaluateAll(_l, acls, ancestors).Compliant) throw new StepFailure("post_check_acl_noncompliant");
        }

        // A crash between the temporary file and the rename of an atomic overwrite leaves a `.hasm-new-<32 hex>` file in the program tree (Q-L30 review L6): the next upgrade or repair removes exactly such files, only plain files
        // (never a link or a folder) directly in the program root or in a folder the package lists, each through the preservation decision and by handle in the port.
        private static readonly System.Text.RegularExpressions.Regex StaleTemp = new(@"^\.hasm-new-[0-9a-f]{32}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        private void RemoveStaleTemporaryFiles(Plan plan)
        {
            foreach (var dir in new[] { _l.ProgramRoot }.Concat(plan.Dirs).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (p.Files.Probe(dir) is not { Exists: true, IsDirectory: true, IsReparsePoint: false }) continue;
                var entries = p.Files.ListEntries(dir) ?? throw new StepFailure("facts_unknown");
                foreach (var e in entries.Where(e => !e.IsDirectory && !e.IsReparsePoint && StaleTemp.IsMatch(e.Name)))
                {
                    var path = dir + "\\" + e.Name;
                    Allow(r.Operation, PathAction.Remove, path, Facts(path, false, false, false));
                    if (!p.Files.RemoveFile(path)) throw new StepFailure("stale_temp_remove_failed");
                }
            }
        }

        // ---------- upgrade and repair: program files only ----------
        private InstallResult Replace(Plan plan)
        {
            _step = "service_stop";
            var wasRunning = p.Services.IsRunning(_l.ServiceName) ?? throw new StepFailure("service_state_unknown");
            _previousSpec = p.Services.Current(_l.ServiceName) ?? throw new StepFailure("service_state_unknown");
            if (wasRunning)
            {
                _stoppedByThisRun = true;                    // set before the call: a stop that failed half way is still undone by a Start in the rollback
                if (!p.Services.Stop(_l.ServiceName)) throw new StepFailure("service_stop_failed");
            }
            _step = "stale_temp_files";
            RemoveStaleTemporaryFiles(plan);
            _step = "program_files";
            foreach (var d in plan.Dirs) if (p.Files.Probe(d) is { Exists: false }) MakeDirectory(d);
            foreach (var f in plan.Files)
            {
                var facts = p.Files.Probe(f.Path) ?? throw new StepFailure("facts_unknown");
                if (!facts.Exists) { MakeFile(f.Path, f.Content); continue; }
                if (facts.IsDirectory || facts.IsReparsePoint) throw new StepFailure("program_path_kind_mismatch");
                var previous = p.Files.ReadAllBytes(f.Path, MaxProgramFileBytes) ?? throw new StepFailure("previous_content_unreadable");
                Allow(r.Operation, PathAction.Overwrite, f.Path, Facts(f.Path, false, false, false));
                if (!p.Files.OverwriteFile(f.Path, f.Content)) throw new StepFailure("overwrite_failed");
                _overwritten.Add((f.Path, previous));
            }
            _step = "service";
            _configureAttempted = true;
            if (!p.Services.Configure(Spec())) throw new StepFailure("service_configure_failed");
            _step = "journal";
            _head = AppendJournal(r.Operation == InstallOperation.Upgrade ? "upgrade" : "repair");
            _step = "post_check";
            var program = p.Acls.Read(_l.ProgramRoot) ?? throw new StepFailure("acl_unreadable");
            if (!AclPolicy.Evaluate(LayoutArea.Program, program, _l).Compliant) throw new StepFailure("post_check_acl_noncompliant");
            if (wasRunning)
            {
                _step = "service_start";
                if (!p.Services.Start(_l.ServiceName)) throw new StepFailure("service_start_failed");
            }
            return Done(r.Operation == InstallOperation.Upgrade ? "upgraded" : "repaired");
        }

        // ---------- recovery of a fresh install that stopped after its intent (Q-L30) ----------
        public InstallResult Recover()
        {
            try
            {
                _step = "recover";
                if (r.Operation != InstallOperation.FreshInstall) throw new StepFailure("recover_not_supported_repeat_the_operation");
                if (r.SetId == Guid.Empty) throw new StepFailure("set_id_invalid");
                var entries = p.Journal.Entries() ?? throw new StepFailure("journal_unreadable");
                if (entries.Count == 0 || entries[^1].PayloadSha256 != InstallTransaction.IntentPayloadSha(r)) throw new StepFailure("no_pending_intent");
                var (files, dirs) = ValidateFiles();
                for (var i = files.Count - 1; i >= 0; i--)
                {
                    var f = files[i];
                    var facts = p.Files.Probe(f.Path) ?? throw new StepFailure("facts_unknown");
                    if (!facts.Exists) continue;
                    if (facts.IsDirectory || facts.IsReparsePoint) { _problems.Add("left_in_place:" + f.Rel); continue; }
                    // hash check and removal on ONE handle in the port (review L2: no swap window between "is it ours" and "delete it")
                    var d = PreservationRules.Decide(_l, InstallOperation.FailedInstallRollback, PathAction.Remove, f.Path, Facts(f.Path, false, true, false));
                    if (!d.Allowed) { _problems.Add("remove_refused:" + d.Code); continue; }
                    if (!p.Files.RemoveFileIfSha256(f.Path, Sha(f.Content))) _problems.Add("left_in_place_modified:" + f.Rel);
                }
                foreach (var d in dirs.OrderByDescending(d => d.Length)) { if (p.Files.Probe(d) is { Exists: true }) RemoveRecovered(d, true); }
                if (p.Files.Probe(_l.ProgramRoot) is { Exists: true, IsDirectory: true, IsReparsePoint: false }) RemoveRecovered(_l.ProgramRoot, true);
                var registered = p.Services.Exists(_l.ServiceName) ?? throw new StepFailure("service_state_unknown");
                if (registered)
                {
                    var cur = p.Services.Current(_l.ServiceName);
                    if (cur is null || cur != Spec()) _problems.Add("service_left_in_place_different_registration");
                    else
                    {
                        // a running OR unknown state is stopped first (bounded by the port); the service is unregistered only after a stop that worked (review L4)
                        var running = p.Services.IsRunning(_l.ServiceName);
                        if (running != false && !p.Services.Stop(_l.ServiceName)) _problems.Add("service_stop_failed");
                        else if (!p.Services.Unregister(_l.ServiceName)) _problems.Add("service_unregister_failed");
                    }
                }
                var leftover = new List<string>();
                foreach (var area in AreaDirs)
                {
                    var probe = p.Files.Probe(_l.PathOf(area));
                    if (probe is { Exists: true }) { _problems.Add("area_left_in_place:" + area.ToString().ToLowerInvariant()); if (probe.IsEmptyDirectory != true) leftover.Add(area.ToString().ToLowerInvariant()); }
                }
                var closing = InstallJournalChain.Next(entries[^1], Sha($"kind=recovered;op={r.Operation};set={r.SetId:D}"));
                if (!p.Journal.Append(closing)) _problems.Add("journal_append_failed");
                var hard = _problems.Any(x => !x.StartsWith("area_left_in_place:", StringComparison.Ordinal));
                // review L5: an area folder that is not empty (the settings file or licence folder this run wrote) stays and blocks the next fresh install (existing gate): never reported as a full success. EMPTY area folders are adopted by the gate (existing_empty_reuse).
                if (!hard && leftover.Count > 0) { _problems.Add("manual_cleanup_needed:" + string.Join(",", leftover)); return new InstallResult(false, "recovered_manual_cleanup_needed", _step, true, _problems, closing); }
                return new InstallResult(!hard, hard ? "recovered_with_problems" : "recovered", _step, true, _problems, closing);
            }
            catch (StepFailure f) { return new InstallResult(false, f.Code, _step, false, _problems, null); }
            catch (Exception) { return new InstallResult(false, "port_exception", _step, false, _problems, null); }
        }

        private void RemoveRecovered(string path, bool isDir)
        {
            try
            {
                var d = PreservationRules.Decide(_l, InstallOperation.FailedInstallRollback, PathAction.Remove, path, Facts(path, isDir, true, false));
                if (!d.Allowed) { _problems.Add("remove_refused:" + d.Code); return; }
                if (!(isDir ? p.Files.RemoveEmptyDirectory(path) : p.Files.RemoveFile(path))) _problems.Add("remove_failed:" + (isDir ? "directory" : "file"));
            }
            catch (Exception) { _problems.Add("remove_failed:port_exception"); }
        }

        // ---------- rollback ----------
        private InstallResult Rollback(string code)
        {
            var failedStep = _step;
            var acted = _intentAppended || _created.Count > 0 || _overwritten.Count > 0 || _serviceRegistered || _configureAttempted || _stoppedByThisRun;
            for (var i = _overwritten.Count - 1; i >= 0; i--)
            {
                var (path, previous) = _overwritten[i];
                try
                {
                    var d = PreservationRules.Decide(_l, r.Operation, PathAction.Overwrite, path, Facts(path, false, false, false));
                    if (!d.Allowed || !p.Files.OverwriteFile(path, previous)) _problems.Add("restore_failed:" + (d.Allowed ? "port" : d.Code));
                }
                catch (Exception) { _problems.Add("restore_failed:port_exception"); }
            }
            for (var i = _created.Count - 1; i >= 0; i--)
            {
                var (path, isDir) = _created[i];
                try
                {
                    var d = PreservationRules.Decide(_l, InstallOperation.FailedInstallRollback, PathAction.Remove, path, Facts(path, isDir, true, false));
                    if (!d.Allowed) { _problems.Add("remove_refused:" + d.Code); continue; }
                    if (!(isDir ? p.Files.RemoveEmptyDirectory(path) : p.Files.RemoveFile(path))) _problems.Add("remove_failed:" + (isDir ? "directory" : "file"));
                }
                catch (Exception) { _problems.Add("remove_failed:port_exception"); }
            }
            if (_configureAttempted && _previousSpec is not null)
            {
                try { if (!p.Services.Configure(_previousSpec)) _problems.Add("service_configure_restore_failed"); } catch (Exception) { _problems.Add("service_configure_restore_failed"); }
            }
            if (_stoppedByThisRun)
            {
                try { if (!p.Services.Start(_l.ServiceName)) _problems.Add("service_start_restore_failed"); } catch (Exception) { _problems.Add("service_start_restore_failed"); }
            }
            if (_serviceRegistered)
            {
                try { if (!p.Services.Unregister(_l.ServiceName)) _problems.Add("service_unregister_failed"); } catch (Exception) { _problems.Add("service_unregister_failed"); }
            }
            if (acted)
            {
                try
                {
                    var entries = p.Journal.Entries();
                    if (entries is null) _problems.Add("journal_unreadable");
                    else if (!p.Journal.Append(InstallJournalChain.Next(entries.Count == 0 ? null : entries[^1], Sha($"kind=rollback;op={r.Operation};step={failedStep};code={code}")))) _problems.Add("journal_append_failed");
                }
                catch (Exception) { _problems.Add("journal_append_failed"); }
            }
            return new InstallResult(false, code, failedStep, acted, _problems, null);
        }
    }
}
