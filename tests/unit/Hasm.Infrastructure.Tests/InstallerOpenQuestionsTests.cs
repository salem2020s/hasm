using System.Text;
using Hasm.Infrastructure.Installer;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 E4 S1b (owner decision D-544): concrete, tested solutions for open questions Q4, Q6, Q9 and Q11. Pure; injectable providers; nothing here claims Windows behaviour.</summary>
public sealed class InstallerOpenQuestionsTests
{
    private const string Svc = @"NT SERVICE\HASM";
    private static InstallLayout Layout(Func<LayoutRequest, LayoutRequest>? tweak = null) => InstallLayout.Resolve(InstallerLayoutTests.Default(tweak)).Layout!;
    private static readonly InstallLayout L = Layout();

    private const AceRights R = AceRights.Read | AceRights.Execute;
    private const AceRights M = R | AceRights.Write | AceRights.Delete | AceRights.CreateChild;
    private const AceRights F = M | AceRights.ChangePermissions | AceRights.TakeOwnership;
    private static AclEntry Allow(string who, AceRights r, AceInheritance i = AceInheritance.All) => new(who, AceType.Allow, r, i);
    private static readonly AclEntry Sys = Allow("NT AUTHORITY\\SYSTEM", F), Adm = Allow(@"BUILTIN\Administrators", F);

    // ================= Q4: program tree inheritance, CREATOR OWNER, app packages; the ACL plan =================

    [Fact]
    public void The_acl_plan_is_compliant_for_every_required_area()
    {
        var plan = AclPlan.ForAll(L);
        Assert.Equal(AclPolicy.RequiredAreas.Count, plan.Count);
        var ancestors = new Dictionary<string, DirectoryAcl> { [@"C:\ProgramData"] = new("S-1-5-18", false, [Sys, Allow(@"BUILTIN\Users", R, AceInheritance.ThisFolder)]) };
        var r = AclPolicy.EvaluateAll(L, plan, ancestors);
        Assert.True(r.Compliant, r.Render());
    }

    [Theory]
    [InlineData("HASM", null, null)]
    [InlineData("HASM2", null, null)]
    [InlineData("Hasm.Prod", null, null)]
    [InlineData("HASM", @"CORP\svc-hasm", "S-1-5-21-1-2-3-1105")]
    [InlineData("HASM", @"CORP\svc-hasm", null)]
    public void The_acl_plan_is_compliant_for_any_service_identity(string name, string? account, string? sid)
    {
        var layout = Layout(r => r with { ServiceName = name, ServiceAccount = account, ServiceAccountSid = sid });
        foreach (var (area, acl) in AclPlan.ForAll(layout))
            Assert.True(AclPolicy.Evaluate(area, acl, layout).Compliant, area.ToString());
    }

    [Fact]
    public void The_acl_plan_is_least_privilege_protected_and_free_of_inherited_principals()
    {
        foreach (var (area, acl) in AclPlan.ForAll(L))
        {
            Assert.True(acl.InheritanceProtected, area.ToString());
            Assert.Equal(AclPlan.PlannedOwner, acl.Owner);
            Assert.DoesNotContain(acl.Entries, e => e.Type == AceType.Deny);
            foreach (var e in acl.Entries)
            {
                var cls = AclPrincipals.Classify(e.Principal, L.ServiceAccount, L.ServiceAccountSid);
                Assert.True(cls is PrincipalClass.System or PrincipalClass.Administrators or PrincipalClass.ServiceAccount or PrincipalClass.Users, $"{area}: {e.Principal}");
                if (cls == PrincipalClass.ServiceAccount) Assert.True(e.Level < AclLevel.Full, area.ToString());
                if (cls == PrincipalClass.Users) Assert.True(area is LayoutArea.Program or LayoutArea.DataRoot && e.Level == AclLevel.Read);
            }
            // the service account holds exactly the minimum of its row, nothing more
            var svcRow = AclPolicy.RulesFor(area).Single(r => r.Who == PrincipalClass.ServiceAccount);
            var svcEntries = acl.Entries.Where(e => AclPrincipals.Classify(e.Principal, L.ServiceAccount, L.ServiceAccountSid) == PrincipalClass.ServiceAccount).ToList();
            Assert.Equal(svcRow.Min, svcEntries.Count == 0 ? AclLevel.None : svcEntries.Max(e => e.Level));
        }
        Assert.Equal(AclPlan.ForAll(L).Select(kv => kv.Key), AclPlan.ForAll(L).Select(kv => kv.Key)); // deterministic order
        Assert.Throws<ArgumentOutOfRangeException>(() => AclPlan.For(LayoutArea.Ancestor, L));
    }

    [Fact]
    public void Program_files_inherited_creator_owner_and_app_packages_never_pass_on_the_program_tree()
    {
        var inherited = new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, R), Allow("CREATOR OWNER", F), Allow("ALL APPLICATION PACKAGES", R), Allow("ALL RESTRICTED APP PACKAGES", R)]);
        var r = AclPolicy.Evaluate(LayoutArea.Program, inherited, L);
        Assert.Contains(r.Findings, f => f.Code == "principal_not_allowed" && f.Principal == "CREATOR OWNER");
        Assert.Equal(2, r.Findings.Count(f => f.Code == "broad_principal_not_allowed"));
        // and an unprotected program ACL (inheritance not broken) is refused whatever it contains
        Assert.Equal(["inheritance_not_protected"], AclPolicy.Evaluate(LayoutArea.Program, AclPlan.For(LayoutArea.Program, L) with { InheritanceProtected = false }, L).Findings.Select(f => f.Code));
    }

    // ================= Q6: preserved-set marker and journal =================

    private static readonly Guid SetA = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly string HeadA = new('a', 64);

    [Theory]
    [InlineData(LayoutArea.Data)]
    [InlineData(LayoutArea.Secrets)]
    [InlineData(LayoutArea.Config)]
    public void Marker_round_trips(LayoutArea area)
    {
        var bytes = PreservedSetMarker.Create(area, SetA, 42, HeadA);
        Assert.True(bytes.Length < PreservedSetMarker.MaxBytes);
        var p = PreservedSetMarker.Parse(bytes);
        Assert.True(p.Ok, p.Code);
        Assert.Equal(new PreservedSetMarker.Marker(1, area.ToString().ToLowerInvariant(), SetA.ToString("D"), 42, HeadA), p.Marker);
        Assert.Equal(bytes, PreservedSetMarker.Create(area, SetA, 42, HeadA)); // deterministic
    }

    [Fact]
    public void Marker_set_id_with_letters_round_trips_and_only_the_canonical_lower_case_form_is_accepted()
    {
        var id = Guid.Parse("ABCDEF01-2345-6789-ABCD-EF0123456789");
        var bytes = PreservedSetMarker.Create(LayoutArea.Data, id, 7, HeadA);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("abcdef01-2345-6789-abcd-ef0123456789", text);
        var parsed = PreservedSetMarker.Parse(bytes);
        Assert.True(parsed.Ok, parsed.Code);
        Assert.Equal("abcdef01-2345-6789-abcd-ef0123456789", parsed.Marker!.SetId);
        // an upper-case id in the file is not canonical and is refused (its checksum would not match either)
        Assert.False(PreservedSetMarker.Parse(Encoding.UTF8.GetBytes(text.Replace("abcdef01-2345-6789-abcd-ef0123456789", "ABCDEF01-2345-6789-ABCD-EF0123456789"))).Ok);
    }

    [Fact]
    public void Marker_creation_refuses_non_canonical_input()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PreservedSetMarker.Create(LayoutArea.Logs, SetA, 1, HeadA));
        Assert.Throws<ArgumentOutOfRangeException>(() => PreservedSetMarker.Create(LayoutArea.DataRoot, SetA, 1, HeadA));
        Assert.Throws<ArgumentException>(() => PreservedSetMarker.Create(LayoutArea.Data, Guid.Empty, 1, HeadA));
        Assert.Throws<ArgumentException>(() => PreservedSetMarker.Create(LayoutArea.Data, SetA, -1, HeadA));
        Assert.Throws<ArgumentException>(() => PreservedSetMarker.Create(LayoutArea.Data, SetA, 1, new string('A', 64)));
        Assert.Throws<ArgumentException>(() => PreservedSetMarker.Create(LayoutArea.Data, SetA, 1, "abc"));
    }

    private static string Text(LayoutArea a = LayoutArea.Data) => Encoding.UTF8.GetString(PreservedSetMarker.Create(a, SetA, 42, HeadA));

    [Theory]
    [InlineData("\"format\":1", "\"format\":2", "marker_format_unsupported")]
    [InlineData("\"kind\":\"data\"", "\"kind\":\"logs\"", "marker_kind_invalid")]
    [InlineData("\"journalSequence\":42", "\"journalSequence\":43", "marker_checksum_mismatch")]
    [InlineData("\"journalSequence\":42", "\"journalSequence\":-1", "marker_journal_invalid")]
    [InlineData("11111111-2222-3333-4444-555555555555", "11111111-2222-3333-4444-555555555556", "marker_checksum_mismatch")]
    [InlineData("11111111-2222-3333-4444-555555555555", "11111111222233334444555555555555", "marker_set_id_invalid")]
    [InlineData("11111111-2222-3333-4444-555555555555", "00000000-0000-0000-0000-000000000000", "marker_set_id_invalid")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "marker_journal_invalid")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab", "marker_checksum_mismatch")]
    [InlineData("\"data\"", "\"secrets\"", "marker_checksum_mismatch")]
    public void Tampered_marker_is_refused_with_a_stable_code(string from, string to, string code)
    {
        var t = Text();
        Assert.Contains(from, t);
        var p = PreservedSetMarker.Parse(Encoding.UTF8.GetBytes(t.Replace(from, to, StringComparison.Ordinal)));
        Assert.False(p.Ok);
        Assert.Equal(code, p.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"format\":1,\"extra\":1}")]
    public void Garbage_is_refused(string text)
    {
        var p = PreservedSetMarker.Parse(Encoding.UTF8.GetBytes(text));
        Assert.False(p.Ok);
        Assert.False(PreservedSetMarker.Parse(null).Ok);
        Assert.False(PreservedSetMarker.Parse(new byte[PreservedSetMarker.MaxBytes + 1]).Ok);
    }

    [Fact]
    public void Marker_with_extra_or_duplicate_members_is_refused()
    {
        var t = Text();
        Assert.Equal("marker_malformed", PreservedSetMarker.Parse(Encoding.UTF8.GetBytes(t.Replace("}", ",\"x\":1}"))).Code);
        Assert.Equal("marker_malformed", PreservedSetMarker.Parse(Encoding.UTF8.GetBytes(t.Replace("\"format\":1,", "\"format\":1,\"format\":1,"))).Code);
    }

    private sealed class FakeProbe : IExistingAreaProbe
    {
        public bool? Exists = true;
        public IReadOnlyList<string>? Names = [];
        public bool NamesAreDirectories;
        public IReadOnlyList<DirEntry>? Entries; // overrides Names when set
        public byte[]? Marker;
        public int Calls, ExistsCalls, ListCalls, ReadCalls;
        public bool? DirectoryExists(string path) { Calls++; ExistsCalls++; return Exists; }
        public IReadOnlyList<DirEntry>? ListEntries(string path) { Calls++; ListCalls++; return Entries ?? Names?.Select(n => new DirEntry(n, NamesAreDirectories, false)).ToList(); }
        public byte[]? ReadFile(string path, int maxBytes) { Calls++; ReadCalls++; return path.EndsWith(PreservedSetMarker.FileName, StringComparison.Ordinal) ? Marker : null; }
    }

    // The install journal is an append-only hash chain; the marker was written when entry MarkerSeq was current, later entries are upgrades and repairs.
    private const int MarkerSeq = 2;
    private static readonly List<InstallJournalEntry> Chain = BuildChain(6);
    private static List<InstallJournalEntry> BuildChain(int n)
    {
        var list = new List<InstallJournalEntry>();
        InstallJournalEntry? prev = null;
        for (var i = 0; i < n; i++) { prev = InstallJournalChain.Next(prev, new string((char)('a' + i), 64)); list.Add(prev); }
        return list;
    }
    private static byte[] MarkerFor(LayoutArea a, Guid? set = null) => PreservedSetMarker.Create(a, set ?? SetA, Chain[MarkerSeq].Sequence, Chain[MarkerSeq].HashSha256);
    private static InstallJournalEvidence Journal(string? set = null, int from = MarkerSeq, int to = 5) => new(set ?? SetA.ToString("D"), [.. Chain.Skip(from).Take(to - from + 1)]);

    [Theory]
    [InlineData(LayoutArea.Data)]
    [InlineData(LayoutArea.Secrets)]
    [InlineData(LayoutArea.Config)]
    public void Classifier_decisions(LayoutArea area)
    {
        ExistingContentOutcome C(FakeProbe p, InstallJournalEvidence? j) => ExistingAreaClassifier.Classify(area, L, p, j);
        var marker = MarkerFor(area);
        FakeProbe P(byte[]? m = null, params string[] names) => new() { Names = names.Length == 0 ? [PreservedSetMarker.FileName] : names, Marker = m ?? marker };

        Assert.Equal(ExistingContentOutcome.Absent, C(new FakeProbe { Exists = false }, null));
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Exists = null }, Journal())); // unknown is never "absent"
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Names = null }, Journal()));
        Assert.Equal(ExistingContentOutcome.EmptyReuse, C(new FakeProbe { Names = [] }, null));
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Names = ["a.db", "b.bin"] }, Journal()));
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, C(P(null, PreservedSetMarker.FileName, "a.db"), Journal()));
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, C(P(), Journal()));
        // after upgrades the journal head has moved on: the chain from the marker's entry to the current head verifies
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, C(P(), Journal(to: MarkerSeq)));
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, C(P(), Journal(to: 5)));
        // journal mismatches
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(P(), null));
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(P(), Journal(set: Guid.NewGuid().ToString("D"))));
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(P(), new InstallJournalEvidence(SetA.ToString("D"), [])));
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(P(), Journal(from: MarkerSeq + 1))); // journal silent about the marker's own entry
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(P(), Journal(from: MarkerSeq - 1, to: 5))); // starts before the marker
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(P(MarkerFor(area)), Journal(to: MarkerSeq - 1))); // truncated journal older than the marker
        // a marker recorded for a different history
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(P(PreservedSetMarker.Create(area, SetA, MarkerSeq, new string('b', 64))), Journal()));
        // marker problems are foreign content
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, new[] { area }.Select(a => ExistingAreaClassifier.Classify(a, L, new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = null }, Journal())).Single());
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(P(Encoding.UTF8.GetBytes("{}")), Journal()));
        var otherArea = area == LayoutArea.Data ? LayoutArea.Secrets : LayoutArea.Data;
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(P(MarkerFor(otherArea)), Journal())); // another area's marker copied here
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(P(null, "HASM-PRESERVED-SET.JSON"), Journal())); // case variant is not the marker
    }

    [Fact]
    public void Journal_chain_verification_rejects_every_tampering()
    {
        var m = PreservedSetMarker.Parse(MarkerFor(LayoutArea.Data)).Marker!;
        Assert.True(InstallJournalChain.Verify(m, Journal()));
        InstallJournalEntry E(int i) => Chain[i];
        InstallJournalEvidence Ev(params InstallJournalEntry[] e) => new(SetA.ToString("D"), e);
        Assert.True(InstallJournalChain.Verify(m, Ev(E(2), E(3), E(4))));
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2), E(4)))); // gap
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2), E(3), E(3)))); // repeated
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2), E(3) with { PreviousHashSha256 = new string('c', 64) }))); // broken link
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2), E(3) with { PayloadSha256 = new string('9', 64) }))); // payload changed, hash no longer matches
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2), E(3) with { HashSha256 = new string('e', 64) })));
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2) with { PayloadSha256 = new string('9', 64) }, E(3)))); // marker entry rewritten
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2), E(3) with { Sequence = 7 })));
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2), E(3) with { HashSha256 = E(3).HashSha256.ToUpperInvariant() }))); // non-canonical hex
        // internally consistent forgeries: only the sequence and link checks can catch them
        var forgedSeq = new InstallJournalEntry(5, E(2).HashSha256, new string('7', 64), InstallJournalChain.ComputeHash(5, E(2).HashSha256, new string('7', 64)));
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2), forgedSeq)));
        var forgedLink = new InstallJournalEntry(3, new string('c', 64), new string('7', 64), InstallJournalChain.ComputeHash(3, new string('c', 64), new string('7', 64)));
        Assert.False(InstallJournalChain.Verify(m, Ev(E(2), forgedLink)));
        var wrongSeqMarker = PreservedSetMarker.Parse(PreservedSetMarker.Create(LayoutArea.Data, SetA, 9, Chain[2].HashSha256)).Marker!;
        Assert.False(InstallJournalChain.Verify(wrongSeqMarker, Journal()));
        Assert.False(InstallJournalChain.Verify(m, null));
        // first entry follows the genesis value
        Assert.Equal(InstallJournalChain.Genesis, Chain[0].PreviousHashSha256);
    }

    [Fact]
    public void Classifier_is_not_applicable_to_other_areas()
    {
        foreach (var a in new[] { LayoutArea.Program, LayoutArea.Logs, LayoutArea.DataRoot })
            Assert.Equal(ExistingContentOutcome.NotApplicable, ExistingAreaClassifier.Classify(a, L, new FakeProbe(), Journal()));
    }

    private static PathFacts Facts(bool? dir = true, bool? rp = false, bool created = false, bool empty = false, bool? anc = false) => new(dir, rp, created, empty, anc, true);

    [Fact]
    public void Marker_creation_is_allowed_only_on_fresh_install_in_data_and_secrets_and_never_overwritten()
    {
        foreach (var dir in new[] { L.DataDir, L.SecretsDir, L.ConfigDir })
        {
            var marker = dir + "\\" + PreservedSetMarker.FileName;
            Assert.True(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, marker, Facts(dir: false)).Allowed);
            Assert.False(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, marker, Facts(dir: true)).Allowed); // must be a file
            foreach (var op in new[] { InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall, InstallOperation.FailedInstallRollback })
                Assert.False(PreservationRules.Decide(L, op, PathAction.Create, marker, Facts(dir: false)).Allowed);
            foreach (var op in new[] { InstallOperation.FreshInstall, InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall, InstallOperation.FailedInstallRollback })
            {
                Assert.False(PreservationRules.Decide(L, op, PathAction.Overwrite, marker, Facts(dir: false, created: true)).Allowed);
                Assert.False(PreservationRules.Decide(L, op, PathAction.Remove, marker, Facts(dir: false, created: false)).Allowed);
            }
        }
        foreach (var other in new[] { L.LogsDir, L.LogsDir + "\\" + PreservedSetMarker.FileName, L.DataRoot + "\\" + PreservedSetMarker.FileName, L.DataDir + @"\sub\" + PreservedSetMarker.FileName, L.DataDir + "\\other.json" })
            Assert.False(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, other, Facts(dir: false)).Allowed, other);
    }

    // ================= Q9: data root and ancestors, aligned with the E2 ancestor rule =================

    private static DirectoryAcl StockProgramData() => new("NT AUTHORITY\\SYSTEM", false,
    [
        Allow(@"BUILTIN\Administrators", F),
        Allow("NT AUTHORITY\\SYSTEM", F),
        Allow(@"BUILTIN\Users", R),
        Allow(@"BUILTIN\Users", AceRights.CreateChild, AceInheritance.ThisFolder | AceInheritance.Subfolders),
        Allow("CREATOR OWNER", F, AceInheritance.Subfolders | AceInheritance.Files),
    ]);

    [Fact]
    public void A_stock_program_data_acl_is_accepted_because_create_rights_cannot_replace_an_existing_child()
    {
        var r = AclPolicy.Evaluate(LayoutArea.Ancestor, StockProgramData(), L, @"C:\ProgramData");
        Assert.True(r.Compliant, r.Render());
    }

    [Theory]
    [InlineData("Everyone", AceRights.Read)]
    [InlineData("Everyone", AceRights.CreateChild)]
    [InlineData(@"BUILTIN\Users", AceRights.CreateChild)]
    [InlineData("Authenticated Users", AceRights.Read | AceRights.CreateChild)]
    [InlineData(@"CORP\alice", AceRights.Read)]
    public void On_an_ancestor_anyone_may_read_and_create_but_nothing_more(string who, AceRights rights)
    {
        var acl = new DirectoryAcl("S-1-5-18", false, [Sys, Allow(who, rights, AceInheritance.ThisFolder)]);
        Assert.True(AclPolicy.Evaluate(LayoutArea.Ancestor, acl, L).Compliant);
    }

    [Theory]
    [InlineData("Everyone", AceRights.Write)]
    [InlineData("Everyone", AceRights.Delete)]
    [InlineData(@"BUILTIN\Users", AceRights.Delete)]
    [InlineData(@"BUILTIN\Users", AceRights.ChangePermissions)]
    [InlineData(@"BUILTIN\Users", AceRights.TakeOwnership)]
    [InlineData(@"CORP\alice", AceRights.Read | AceRights.Delete)]
    [InlineData(Svc, AceRights.CreateChild | AceRights.Write)]
    public void On_an_ancestor_nothing_that_can_remove_replace_or_re_permission_a_child_is_accepted(string who, AceRights rights)
    {
        var acl = new DirectoryAcl("S-1-5-18", false, [Sys, Allow(who, rights, AceInheritance.ThisFolder)]);
        Assert.False(AclPolicy.Evaluate(LayoutArea.Ancestor, acl, L).Compliant);
    }

    [Fact]
    public void Create_rights_are_not_a_free_pass_outside_ancestors()
    {
        foreach (var area in new[] { LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Logs, LayoutArea.Program })
        {
            var plan = AclPlan.For(area, L);
            var withUsers = plan with { Entries = [.. plan.Entries, Allow(@"BUILTIN\Users", AceRights.CreateChild)] };
            var expected = area == LayoutArea.Program ? "rights_exceed_allowed" : "broad_principal_not_allowed";
            Assert.Contains(AclPolicy.Evaluate(area, withUsers, L).Findings, f => f.Code == expected && f.Principal == @"BUILTIN\Users");
        }
        // the service account's read-only rows reject a create-only grant; its Modify rows accept it
        Assert.Contains(AclPolicy.Evaluate(LayoutArea.Config, AclPlan.For(LayoutArea.Config, L) with { Entries = [Sys, Adm, Allow(Svc, R | AceRights.CreateChild)] }, L).Findings, f => f.Code == "rights_exceed_allowed");
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.Data, AclPlan.For(LayoutArea.Data, L), L).Findings);
        // Users CreateChild on the program tree exceeds the Read maximum
        Assert.Contains(AclPolicy.Evaluate(LayoutArea.Program, AclPlan.For(LayoutArea.Program, L) with { Entries = [Sys, Adm, Allow(Svc, R), Allow(@"BUILTIN\Users", R | AceRights.CreateChild)] }, L).Findings, f => f.Code == "rights_exceed_allowed");
    }

    // ----- property: whatever the helper accepts, the E2 runtime rule (copied below from WindowsServiceHost) accepts too -----
    private const int WriteMask = 0x2 | 0x4 | 0x10 | 0x40 | 0x100 | 0x10000 | 0x40000 | 0x80000 | 0x40000000 | 0x10000000;
    private const int RemoveOrChangeMask = 0x40 | 0x10000 | 0x40000 | 0x80000 | 0x40000000 | 0x10000000;
    private static readonly HashSet<string> E2Allowed = new(StringComparer.OrdinalIgnoreCase) { "S-1-5-18", "S-1-5-32-544", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", "S-1-3-0" };

    private static int Mask(AceRights r) =>
        ((r & AceRights.Read) != 0 ? 0x1 | 0x8 | 0x80 | 0x20000 : 0) | ((r & AceRights.Execute) != 0 ? 0x20 : 0)
        | ((r & AceRights.CreateChild) != 0 ? 0x2 | 0x4 | 0x10 | 0x100 : 0) | ((r & AceRights.Write) != 0 ? 0x40000000 : 0)
        | ((r & AceRights.Delete) != 0 ? 0x40 | 0x10000 : 0) | ((r & AceRights.ChangePermissions) != 0 ? 0x40000 : 0) | ((r & AceRights.TakeOwnership) != 0 ? 0x80000 : 0);

    private static bool E2(IEnumerable<AclEntry> entries, string owner, string svcSid, int mask)
    {
        bool Allowed(string sid) => E2Allowed.Contains(sid) || string.Equals(sid, svcSid, StringComparison.OrdinalIgnoreCase);
        if (!Allowed(owner) || owner == "S-1-3-0") return false;
        return !entries.Any(e => e.Type == AceType.Allow && (Mask(e.Rights) & mask) != 0 && !Allowed(e.Principal));
    }

    private static readonly string[] Sids = ["S-1-5-18", "S-1-5-32-544", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", "SVC", "S-1-5-32-545", "S-1-1-0", "S-1-3-0", "S-1-5-21-9-9-9-1001"];
    private static readonly AceRights[] Rights = [AceRights.None, R, M, F];

    private static IEnumerable<(List<AclEntry> entries, int[] pick)> Combos(int principals, string svcSid)
    {
        var total = (int)Math.Pow(Rights.Length, principals);
        for (var n = 0; n < total; n++)
        {
            var pick = new int[principals];
            var x = n;
            var list = new List<AclEntry>();
            for (var i = 0; i < principals; i++)
            {
                pick[i] = x % Rights.Length; x /= Rights.Length;
                if (Rights[pick[i]] != AceRights.None) list.Add(Allow(Sids[i] == "SVC" ? svcSid : Sids[i], Rights[pick[i]]));
            }
            yield return (list, pick);
        }
    }

    [Fact]
    public void Q11a_every_logs_acl_the_helper_accepts_is_also_accepted_by_the_e2_runtime_rule()
    {
        var svcSid = L.ServiceAccountSid!;
        var accepted = 0;
        foreach (var owner in new[] { "S-1-5-18", "S-1-5-32-544", "SVC", "S-1-3-0", "S-1-5-32-545" })
        {
            var ownerSid = owner == "SVC" ? svcSid : owner;
            foreach (var (entries, _) in Combos(Sids.Length, svcSid))
            {
                var ok = AclPolicy.Evaluate(LayoutArea.Logs, new DirectoryAcl(ownerSid, true, entries), L).Compliant;
                if (!ok) continue;
                accepted++;
                Assert.True(E2(entries, ownerSid, svcSid, WriteMask), string.Join(";", entries.Select(e => e.Principal + ":" + e.Rights)) + " owner " + owner);
            }
        }
        Assert.True(accepted > 0);
    }

    [Fact]
    public void Q11a_the_helper_is_stricter_than_e2_in_exactly_two_documented_ways()
    {
        var svcSid = L.ServiceAccountSid!;
        var good = new List<AclEntry> { Allow("S-1-5-18", F), Allow("S-1-5-32-544", F), Allow(svcSid, M) };
        Assert.True(AclPolicy.Evaluate(LayoutArea.Logs, new DirectoryAcl("S-1-5-18", true, good), L).Compliant);
        // (1) service-account owner: E2 accepts, helper refuses
        Assert.True(E2(good, svcSid, svcSid, WriteMask));
        Assert.False(AclPolicy.Evaluate(LayoutArea.Logs, new DirectoryAcl(svcSid, true, good), L).Compliant);
        // (2) CREATOR OWNER ACE: E2 accepts, helper refuses
        var withCreator = new List<AclEntry>(good) { Allow("S-1-3-0", F) };
        Assert.True(E2(withCreator, "S-1-5-18", svcSid, WriteMask));
        Assert.False(AclPolicy.Evaluate(LayoutArea.Logs, new DirectoryAcl("S-1-5-18", true, withCreator), L).Compliant);
    }

    [Fact]
    public void Q9_every_ancestor_acl_the_helper_accepts_is_also_accepted_by_the_e2_ancestor_rule()
    {
        var svcSid = L.ServiceAccountSid!;
        var accepted = 0;
        foreach (var owner in new[] { "S-1-5-18", "S-1-5-32-544", "S-1-5-32-545" })
            foreach (var (entries, _) in Combos(Sids.Length, svcSid))
            {
                var ok = AclPolicy.Evaluate(LayoutArea.Ancestor, new DirectoryAcl(owner, false, entries), L).Compliant;
                if (!ok) continue;
                accepted++;
                Assert.True(E2(entries, owner, svcSid, RemoveOrChangeMask), string.Join(";", entries.Select(e => e.Principal + ":" + e.Rights)) + " owner " + owner);
            }
        Assert.True(accepted > 0);
    }

    // ================= Q11(b): the data root on rollback =================

    [Fact]
    public void Q11b_rollback_removes_the_data_root_only_when_created_by_this_run_and_completely_empty()
    {
        bool Allowed(PathFacts f, InstallOperation op = InstallOperation.FailedInstallRollback, PathAction a = PathAction.Remove) => PreservationRules.Decide(L, op, a, L.DataRoot, f).Allowed;
        Assert.True(Allowed(Facts(created: true, empty: true)));
        Assert.False(Allowed(Facts(created: false, empty: true)));
        Assert.False(Allowed(Facts(created: true, empty: false)));
        Assert.False(Allowed(Facts(dir: false, created: true, empty: true)));
        Assert.False(Allowed(Facts(rp: true, created: true, empty: true)));
        Assert.False(Allowed(Facts(anc: true, created: true, empty: true)));
        Assert.False(Allowed(Facts(dir: null, created: true, empty: true)));
        Assert.False(Allowed(Facts(created: true, empty: true), InstallOperation.FailedInstallRollback, PathAction.Overwrite));
        foreach (var op in new[] { InstallOperation.FreshInstall, InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall })
            Assert.False(Allowed(Facts(created: true, empty: true), op));
        // ancestors of the data root and siblings are still never touched
        Assert.False(PreservationRules.Decide(L, InstallOperation.FailedInstallRollback, PathAction.Remove, @"C:\ProgramData", Facts(created: true, empty: true)).Allowed);
        Assert.False(PreservationRules.Decide(L, InstallOperation.FailedInstallRollback, PathAction.Remove, @"C:\ProgramData\HASM2", Facts(created: true, empty: true)).Allowed);
    }

    // ================= Q11(c): installer-written config content =================

    [Fact]
    public void Q11c_fresh_install_may_create_only_the_closed_list_inside_config()
    {
        var license = L.ConfigDir + @"\license";
        var settings = L.ConfigDir + @"\" + InstallerWritablePaths.SettingsFileName;
        Assert.True(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, license, Facts(dir: true)).Allowed);
        Assert.False(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, license, Facts(dir: false)).Allowed);
        Assert.True(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, settings, Facts(dir: false)).Allowed);
        Assert.False(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, settings, Facts(dir: true)).Allowed);
        foreach (var path in new[] { license, settings })
        {
            foreach (var op in new[] { InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall, InstallOperation.FailedInstallRollback })
                Assert.False(PreservationRules.Decide(L, op, PathAction.Create, path, Facts(dir: path == license)).Allowed);
            foreach (var op in new[] { InstallOperation.FreshInstall, InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall, InstallOperation.FailedInstallRollback })
            {
                Assert.False(PreservationRules.Decide(L, op, PathAction.Overwrite, path, Facts(dir: path == license, created: true)).Allowed);
                Assert.False(PreservationRules.Decide(L, op, PathAction.Remove, path, Facts(dir: path == license, created: false)).Allowed);
            }
        }
        foreach (var other in new[] { L.ConfigDir + @"\appsettings.json", license + @"\entitlement.json", L.ConfigDir + @"\license2", L.SecretsDir + @"\license", L.SecretsDir + @"\key.bin", L.DataDir + @"\" + InstallerWritablePaths.SettingsFileName, L.ConfigDir + @"\sub\" + InstallerWritablePaths.SettingsFileName })
            Assert.False(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, other, Facts(dir: false)).Allowed, other);
        Assert.Equal(5, InstallerWritablePaths.All.Count);
    }

    [Fact]
    public void Q11c_settings_content_guard()
    {
        string? C(string json) => SettingsContentGuard.Check(Encoding.UTF8.GetBytes(json));
        Assert.Null(C("""{ "Hasm": { "Service": { "ServiceName": "HASM", "LogDirectory": "C:\\ProgramData\\HASM\\logs" } }, "Kestrel": { "Endpoints": { "Https": { "Url": "https://0.0.0.0:7241" } } }, "Database": { "Host": "db1", "Port": 5432, "Name": "hasm_system" } }"""));
        Assert.Equal("settings_unreadable", SettingsContentGuard.Check(null));
        Assert.Equal("settings_unreadable", SettingsContentGuard.Check([]));
        Assert.Equal("settings_too_large", SettingsContentGuard.Check(new byte[SettingsContentGuard.MaxBytes + 1]));
        Assert.Equal("settings_malformed", C("not json"));
        Assert.Equal("settings_malformed", C("""{ "a": 1, }"""));
        Assert.Equal("settings_malformed", C("""{ /* c */ "a": 1 }"""));
        Assert.Equal("settings_not_object", C("[]"));
        Assert.Equal("settings_not_object", C("\"x\""));
        Assert.Equal("settings_duplicate_key", C("""{ "a": 1, "A": 2 }"""));
        foreach (var key in new[]
        {
            "Password", "DbPassword", "secret", "ClientSecret", "PrivateKey", "private-key", "Private Key", "private.key", "ApiKey", "api_key", "api-key", "AccessToken", "Credential", "CertPfx", "Passphrase",
            "ConnectionString", "ConnectionStrings", "BearerToken", "Cookie", "EncryptionKey", "encryption_key", "MasterKey", "SigningKey", "AccessKey", "AccountKey", "LicenseKey", "Authorization", "Jwt", "JwtSecret", "HmacKey", "Hmac",
            "KeyRing", "Salt", "SharedAccessSignature", "SomethingKey", "Keys", "Pass-Word", "pass_word", "Pass Word", "p.a.s.s.w.o.r.d", "Client-Secret", "To-Ken", "Pri_vate_Key",
        })
        {
            Assert.Equal("settings_secret_like_key", C($$"""{ "{{key}}": "x" }"""));
            Assert.Equal("settings_secret_like_key", C($$"""{ "outer": { "inner": [ { "{{key}}": 1 } ] } }"""));
        }
        // the PEM header is assembled at run time so that no private-key marker appears as a literal in the repository
        var pem = string.Join(" ", "-----" + "BEGIN", "PRIV" + "ATE", "KEY-----");
        var b64 = Convert.ToBase64String(Enumerable.Range(0, 48).Select(i => (byte)(i * 7 + 3)).ToArray());
        var hex64 = new string('a', 64);
        foreach (var value in new[]
        {
            "Host=db;Password=abc", "host=db;PWD=abc", "Host=db;Password = abc", "Password : abc", "user id=a; pwd =b", pem, "Bearer abc.def", "Basic dXNlcjpwYXNz", "Authorization: Bearer x",
            "AccountKey=zzz", "AccountKey = zzz", "SharedAccessKey=zzz", "AccessKey=zzz", "ApiKey: abc", "token=abc", "secret = x",
            "postgres://user:pass@host/db", "https://u:p@example.org/x", "Host=db;Username=a;Password=;", b64, hex64, new string('x', 40),
        })
            Assert.Equal("settings_secret_like_value", C($$"""{ "x": { "y": ["{{value}}"] } }"""));
        // ordinary values stay acceptable
        foreach (var ok in new[] { "https://0.0.0.0:7241", "postgres://db1:5432/hasm", @"C:\\ProgramData\\HASM\\logs", "db1.example.org", "HASM", "5432", "a reasonably long descriptive name without any secrets" })
            Assert.Null(C($$"""{ "x": "{{ok}}" }"""));
        foreach (var okKey in new[] { "Host", "Port", "Url", "LogDirectory", "ServiceName", "Thumbprint", "Endpoints" })
            Assert.Null(C($$"""{ "{{okKey}}": "v" }"""));
        Assert.Equal("settings_malformed", C("""{ "a": {"b": {"c": {"d": {"e": {"f": {"g": {"h": {"i": 1}}}}}}}} }"""));
    }

    // ================= Q11(b)/Q6: write order and rollback =================

    private sealed class SimFs
    {
        public readonly HashSet<string> Dirs = new(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase);
        public bool IsEmpty(string dir) => !Dirs.Any(d => d.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) && !Files.Any(f => f.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The documented fresh-install order: data root, area directories, (ACL plan applied and verified: not simulated), listed placement directory and settings file, markers LAST.</summary>
    private static List<(string path, bool dir)> FreshInstallOrder() =>
    [
        (L.DataRoot, true), (L.ConfigDir, true), (L.SecretsDir, true), (L.DataDir, true), (L.LogsDir, true),
        (L.ConfigDir + @"\license", true), (L.ConfigDir + @"\" + InstallerWritablePaths.SettingsFileName, false),
        (L.DataDir + @"\" + PreservedSetMarker.FileName, false), (L.SecretsDir + @"\" + PreservedSetMarker.FileName, false), (L.ConfigDir + @"\" + PreservedSetMarker.FileName, false),
    ];

    [Fact]
    public void Failed_install_rolls_back_to_nothing_after_failure_at_every_step_in_the_documented_order()
    {
        var order = FreshInstallOrder();
        for (var failAt = 1; failAt <= order.Count; failAt++)
        {
            var fs = new SimFs();
            // forward: every step must be allowed by Decide; the step number `failAt` is the one that fails (it is not created)
            for (var i = 0; i < failAt - 1; i++)
            {
                var (path, dir) = order[i];
                var d = PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, path, Facts(dir: dir, created: true));
                Assert.True(d.Allowed, $"create {path}: {d.Code}");
                (dir ? fs.Dirs : fs.Files).Add(path);
            }
            // rollback in reverse order of creation
            for (var i = failAt - 2; i >= 0; i--)
            {
                var (path, dir) = order[i];
                var d = PreservationRules.Decide(L, InstallOperation.FailedInstallRollback, PathAction.Remove, path, Facts(dir: dir, created: true, empty: dir && fs.IsEmpty(path)));
                Assert.True(d.Allowed, $"rollback {path} (failed at step {failAt}): {d.Code}");
                (dir ? fs.Dirs : fs.Files).Remove(path);
            }
            Assert.Empty(fs.Dirs);
            Assert.Empty(fs.Files); // in particular no marker survives to block the next install
        }
    }

    [Fact]
    public void Rollback_never_removes_a_listed_path_it_did_not_create_or_a_non_empty_directory_or_the_wrong_kind()
    {
        var marker = L.DataDir + @"\" + PreservedSetMarker.FileName;
        var license = L.ConfigDir + @"\license";
        bool Ok(string p, PathFacts f) => PreservationRules.Decide(L, InstallOperation.FailedInstallRollback, PathAction.Remove, p, f).Allowed;
        Assert.True(Ok(marker, Facts(dir: false, created: true)));
        Assert.False(Ok(marker, Facts(dir: false, created: false))); // a marker from an earlier install is preserved data
        Assert.False(Ok(marker, Facts(dir: true, created: true)));
        Assert.False(Ok(marker, Facts(dir: false, created: true, rp: true)));
        Assert.False(Ok(marker, Facts(dir: false, created: true, anc: true)));
        Assert.False(Ok(marker, Facts(dir: null, created: true)));
        Assert.True(Ok(license, Facts(dir: true, created: true, empty: true)));
        Assert.False(Ok(license, Facts(dir: true, created: true, empty: false)));
        Assert.False(Ok(license, Facts(dir: true, created: false, empty: true)));
        Assert.False(Ok(L.DataDir + @"\other.bin", Facts(dir: false, created: true))); // not a listed path
        foreach (var op in new[] { InstallOperation.FreshInstall, InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall })
            Assert.False(PreservationRules.Decide(L, op, PathAction.Remove, marker, Facts(dir: false, created: true)).Allowed);
    }

    // ================= Q9/Q6: pre-existing (squatted) folders as found =================

    private sealed class FakeAcls : IAclReader
    {
        public DirectoryAcl? Acl;
        public DirectoryAcl? Read(string path) => Acl;
    }

    private static DirectoryAcl Planned(LayoutArea a) => AclPlan.For(a, L);

    [Theory]
    [InlineData(LayoutArea.DataRoot)]
    [InlineData(LayoutArea.Config)]
    [InlineData(LayoutArea.Secrets)]
    [InlineData(LayoutArea.Data)]
    [InlineData(LayoutArea.Logs)]
    public void An_existing_folder_is_inspected_as_found_and_squatting_is_refused(LayoutArea area)
    {
        ExistingFolderVerdict G(FakeProbe p, DirectoryAcl? acl, InstallJournalEvidence? j = null) => ExistingFolderGate.Check(area, L, p, new FakeAcls { Acl = acl }, j);
        var emptyDir = new FakeProbe { Names = [] };

        Assert.Equal(new ExistingFolderVerdict(true, "absent_create"), G(new FakeProbe { Exists = false }, null));
        Assert.Equal("existing_state_unknown", G(new FakeProbe { Exists = null }, Planned(area)).Code);
        Assert.Equal("existing_acl_unreadable", G(emptyDir, null).Code);
        Assert.True(G(emptyDir, Planned(area)).Proceed);

        // a folder created by an ordinary user: owner not trusted, user holds rights: refused whatever it contains, never re-owned or re-permissioned
        var squatted = new DirectoryAcl(@"CORP\mallory", true, [.. Planned(area).Entries, new AclEntry(@"CORP\mallory", AceType.Allow, AceRights.Read | AceRights.Write | AceRights.Delete | AceRights.ChangePermissions, AceInheritance.All)]);
        Assert.Equal("existing_untrusted_refused", G(emptyDir, squatted).Code);
        Assert.Equal("existing_untrusted_refused", G(emptyDir, Planned(area) with { Owner = @"CORP\mallory" }).Code);
        Assert.Equal("existing_untrusted_refused", G(emptyDir, Planned(area) with { InheritanceProtected = false }).Code);
        Assert.Equal("existing_untrusted_refused", G(emptyDir, Planned(area) with { Entries = [.. Planned(area).Entries, new AclEntry("Everyone", AceType.Allow, AceRights.Read, AceInheritance.All)] }).Code);
        // inherited-from-ProgramData ACL as a user-created folder would get (Users create rights flow in): refused
        Assert.False(G(emptyDir, new DirectoryAcl(@"CORP\mallory", false, [new AclEntry(@"BUILTIN\Users", AceType.Allow, AceRights.Read | AceRights.Write | AceRights.CreateChild, AceInheritance.All)])).Proceed);
    }

    [Fact]
    public void Existing_folder_content_rules_per_area()
    {
        ExistingFolderVerdict G(LayoutArea a, FakeProbe p, InstallJournalEvidence? j = null) => ExistingFolderGate.Check(a, L, p, new FakeAcls { Acl = Planned(a) }, j);
        // data root: only the four area folders
        Assert.Equal("existing_ok", G(LayoutArea.DataRoot, new FakeProbe { Names = ["config", "secrets", "data", "logs"], NamesAreDirectories = true }).Code);
        Assert.Equal("existing_ok", G(LayoutArea.DataRoot, new FakeProbe { Names = [] }).Code);
        Assert.Equal("existing_foreign_content", G(LayoutArea.DataRoot, new FakeProbe { Names = ["config", "payload.exe"], NamesAreDirectories = true }).Code);
        // N3: the four names must be directories, plain (no reparse point) and spelled exactly; case variants and same-named files are refused
        Assert.Equal("existing_foreign_content", G(LayoutArea.DataRoot, new FakeProbe { Names = ["config", "SECRETS"], NamesAreDirectories = true }).Code);
        Assert.Equal("existing_foreign_content", G(LayoutArea.DataRoot, new FakeProbe { Names = ["Config"], NamesAreDirectories = true }).Code);
        Assert.Equal("existing_foreign_content", G(LayoutArea.DataRoot, new FakeProbe { Names = ["config", "data"], NamesAreDirectories = false }).Code); // files with the right names
        Assert.Equal("existing_foreign_content", G(LayoutArea.DataRoot, new FakeProbe { Entries = [new DirEntry("config", true, true)] }).Code); // a junction named config
        Assert.Equal("existing_foreign_content", G(LayoutArea.DataRoot, new FakeProbe { Names = null }).Code);
        // logs: ACL gate only
        Assert.Equal("existing_ok", G(LayoutArea.Logs, new FakeProbe { Names = ["a.log", "b.log"] }).Code);
        // config, secrets, data: empty reuse, adopt a preserved set, or refuse
        foreach (var a in new[] { LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data })
        {
            Assert.Equal("existing_empty_reuse", G(a, new FakeProbe { Names = [] }).Code);
            Assert.Equal("existing_foreign_content", G(a, new FakeProbe { Names = ["appsettings.json"] }).Code);
            Assert.Equal("existing_adopt_preserved_set", G(a, new FakeProbe { Names = [PreservedSetMarker.FileName, "x"], Marker = MarkerFor(a) }, Journal()).Code);
            Assert.Equal("existing_journal_mismatch", G(a, new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = MarkerFor(a) }, Journal(from: MarkerSeq + 1)).Code);
            Assert.Equal("existing_journal_mismatch", G(a, new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = MarkerFor(a) }, null).Code);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => ExistingFolderGate.Check(LayoutArea.Program, L, new FakeProbe(), new FakeAcls(), null));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExistingFolderGate.Check(LayoutArea.Ancestor, L, new FakeProbe(), new FakeAcls(), null));
    }

    [Fact]
    public void The_gate_interfaces_have_no_write_members_so_it_cannot_repair_what_it_finds()
    {
        foreach (var t in new[] { typeof(IAclReader), typeof(IExistingAreaProbe) })
            Assert.All(t.GetMethods(), m => Assert.Matches("^(Read|ReadFile|DirectoryExists|ListEntries)$", m.Name));
    }

    // ================= Round 2: journal anchor, exclusive creation, one snapshot, guard refinements =================

    [Fact]
    public void N1_without_an_anchor_a_truncated_or_forked_journal_is_accepted_but_with_an_anchor_it_is_not()
    {
        var m = PreservedSetMarker.Parse(MarkerFor(LayoutArea.Data)).Marker!;
        var setId = SetA.ToString("D");
        InstallJournalEvidence Ev(IEnumerable<InstallJournalEntry> e, JournalAnchor? a = null) => new(setId, [.. e], a);
        var head = Chain[5];
        var anchor = new JournalAnchor(head.Sequence, head.HashSha256);

        // pinned behaviour WITHOUT an anchor: cut back to the marker's own entry, rolled back to an intermediate entry, and a fork appended after the marker's entry are all accepted (freshness is not provable from the chain alone)
        Assert.True(InstallJournalChain.Verify(m, Ev(Chain.Skip(2).Take(1))));
        Assert.True(InstallJournalChain.Verify(m, Ev(Chain.Skip(2).Take(3))));
        var fork = InstallJournalChain.Next(Chain[2], new string('f', 64));
        Assert.True(InstallJournalChain.Verify(m, Ev([Chain[2], fork])));
        // WITH the anchored head every one of them is refused, and the genuine full chain is still accepted
        Assert.False(InstallJournalChain.Verify(m, Ev(Chain.Skip(2).Take(1), anchor)));
        Assert.False(InstallJournalChain.Verify(m, Ev(Chain.Skip(2).Take(3), anchor)));
        Assert.False(InstallJournalChain.Verify(m, Ev([Chain[2], fork], anchor)));
        Assert.True(InstallJournalChain.Verify(m, Ev(Chain.Skip(2), anchor)));
        Assert.False(InstallJournalChain.Verify(m, Ev(Chain.Skip(2), new JournalAnchor(5, new string('1', 64)))));
        Assert.False(InstallJournalChain.Verify(m, Ev(Chain.Skip(2), new JournalAnchor(6, head.HashSha256))));
    }

    [Fact]
    public void N1_accepting_a_stale_journal_cannot_cause_data_loss_because_adoption_writes_nothing()
    {
        // the classifier outcome for a truncated journal is adoption ...
        var stale = ExistingAreaClassifier.Classify(LayoutArea.Data, L, new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = MarkerFor(LayoutArea.Data) }, Journal(to: MarkerSeq));
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, stale);
        // ... and adoption never authorises a write: every overwrite and removal in every preserved area stays denied for every operation (only the program tree is ever replaced)
        foreach (var area in new[] { LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs })
            foreach (var path in new[] { L.PathOf(area), L.PathOf(area) + @"\file.bin", L.PathOf(area) + @"\" + PreservedSetMarker.FileName })
                foreach (var op in new[] { InstallOperation.FreshInstall, InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall })
                    foreach (var action in new[] { PathAction.Overwrite, PathAction.Remove })
                        Assert.False(PreservationRules.Decide(L, op, action, path, Facts(dir: path == L.PathOf(area), created: false, empty: false)).Allowed, $"{op} {action} {path}");
    }

    [Fact]
    public void N7_a_sequence_zero_entry_must_follow_genesis()
    {
        var payload = new string('7', 64);
        var other = new string('c', 64);
        var bad0 = new InstallJournalEntry(0, other, payload, InstallJournalChain.ComputeHash(0, other, payload));
        var marker0 = PreservedSetMarker.Parse(PreservedSetMarker.Create(LayoutArea.Data, SetA, 0, bad0.HashSha256)).Marker!;
        Assert.False(InstallJournalChain.Verify(marker0, new InstallJournalEvidence(SetA.ToString("D"), [bad0])));
        var good0 = InstallJournalChain.Next(null, payload);
        var markerGood = PreservedSetMarker.Parse(PreservedSetMarker.Create(LayoutArea.Data, SetA, 0, good0.HashSha256)).Marker!;
        Assert.True(InstallJournalChain.Verify(markerGood, new InstallJournalEvidence(SetA.ToString("D"), [good0])));
    }

    [Fact]
    public void N6_an_upper_case_set_id_is_refused_even_when_its_checksum_is_valid()
    {
        var id = "ABCDEF01-2345-6789-ABCD-EF0123456789";
        var body = $"hasm-preserved-set;format=1;kind=data;set={id};seq=7;head={HeadA}";
        var checksum = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        var json = $$"""{"format":1,"kind":"data","setId":"{{id}}","journalSequence":7,"journalHeadSha256":"{{HeadA}}","checksum":"{{checksum}}"}""";
        var p = PreservedSetMarker.Parse(Encoding.UTF8.GetBytes(json));
        Assert.False(p.Ok);
        Assert.Equal("marker_set_id_invalid", p.Code);
        // the same marker with the lower-case id and ITS checksum is accepted (so the refusal is about the case only)
        var lower = id.ToLowerInvariant();
        var checksumLower = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(body.Replace(id, lower))));
        Assert.True(PreservedSetMarker.Parse(Encoding.UTF8.GetBytes(json.Replace(id, lower).Replace(checksum, checksumLower))).Ok);
    }

    [Fact]
    public void N2_create_is_refused_unless_the_caller_states_exclusive_create_new_semantics()
    {
        var creates = new[] { (L.DataRoot, true), (L.ConfigDir, true), (L.SecretsDir, true), (L.ConfigDir + @"\license", true), (L.DataDir + @"\" + PreservedSetMarker.FileName, false), (L.ProgramRoot, true), (L.ProgramRoot + @"\backend", true) };
        foreach (var (path, dir) in creates)
        {
            var open = new PathFacts(dir, false, false, false, false); // ExclusiveCreate defaults to false
            var d = PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, path, open);
            Assert.False(d.Allowed, path);
            Assert.Equal("create_not_exclusive", d.Code);
            Assert.True(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, path, open with { ExclusiveCreate = true }).Allowed, path);
        }
        Assert.False(new PathFacts(true, false, false, false, false).ExclusiveCreate);
    }

    [Fact]
    public void N2_a_folder_found_absent_is_verified_again_after_creation()
    {
        ExistingFolderVerdict V(LayoutArea a, FakeProbe p, DirectoryAcl? acl) => ExistingFolderGate.VerifyCreated(a, L, p, new FakeAcls { Acl = acl });
        foreach (var a in new[] { LayoutArea.DataRoot, LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs })
        {
            Assert.Equal("created_verified", V(a, new FakeProbe { Names = [] }, Planned(a)).Code);
            Assert.Equal("created_folder_missing", V(a, new FakeProbe { Exists = false }, Planned(a)).Code);
            Assert.Equal("created_folder_missing", V(a, new FakeProbe { Exists = null }, Planned(a)).Code);
            Assert.Equal("created_folder_not_empty", V(a, new FakeProbe { Names = ["planted.dll"] }, Planned(a)).Code);
            Assert.Equal("created_folder_not_empty", V(a, new FakeProbe { Names = null }, Planned(a)).Code);
            Assert.Equal("created_acl_unreadable", V(a, new FakeProbe { Names = [] }, null).Code);
            // someone else's folder (created in the gap): wrong owner, or an ACL that lets a user in
            Assert.Equal("created_folder_untrusted", V(a, new FakeProbe { Names = [] }, Planned(a) with { Owner = @"CORP\mallory" }).Code);
            Assert.Equal("created_folder_untrusted", V(a, new FakeProbe { Names = [] }, new DirectoryAcl(@"CORP\mallory", false, [new AclEntry(@"BUILTIN\Users", AceType.Allow, AceRights.Read | AceRights.Write | AceRights.CreateChild, AceInheritance.All)])).Code);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => ExistingFolderGate.VerifyCreated(LayoutArea.Program, L, new FakeProbe(), new FakeAcls()));
    }

    [Fact]
    public void N2_every_decision_works_from_one_snapshot_and_never_re_reads_the_folder()
    {
        foreach (var area in new[] { LayoutArea.DataRoot, LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs })
        {
            var probe = new FakeProbe { Names = [PreservedSetMarker.FileName, "x"], Marker = MarkerFor(area == LayoutArea.Config ? LayoutArea.Config : area == LayoutArea.Secrets ? LayoutArea.Secrets : LayoutArea.Data) };
            ExistingFolderGate.Check(area, L, probe, new FakeAcls { Acl = Planned(area) }, Journal());
            Assert.True(probe.ExistsCalls <= 1 && probe.ListCalls <= 1 && probe.ReadCalls <= 1, $"{area}: exists {probe.ExistsCalls}, list {probe.ListCalls}, read {probe.ReadCalls}");
        }
        var p2 = new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = MarkerFor(LayoutArea.Data) };
        ExistingAreaClassifier.Classify(LayoutArea.Data, L, p2, Journal());
        Assert.Equal((1, 1, 1), (p2.ExistsCalls, p2.ListCalls, p2.ReadCalls));
        // the snapshot-based decision is a pure function: the same snapshot gives the same answer without touching any probe
        var snap = ExistingAreaClassifier.Snapshot(L.DataDir, new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = MarkerFor(LayoutArea.Data) });
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, ExistingAreaClassifier.Classify(LayoutArea.Data, snap, Journal()));
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, ExistingAreaClassifier.Classify(LayoutArea.Data, snap, Journal()));
        // a marker that is a directory or a junction is never read and never trusted
        foreach (var bad in new[] { new DirEntry(PreservedSetMarker.FileName, true, false), new DirEntry(PreservedSetMarker.FileName, false, true) })
        {
            var pr = new FakeProbe { Entries = [bad], Marker = MarkerFor(LayoutArea.Data) };
            Assert.Equal(ExistingContentOutcome.RefuseForeignContent, ExistingAreaClassifier.Classify(LayoutArea.Data, L, pr, Journal()));
            Assert.Equal(0, pr.ReadCalls);
        }
        // the exact name next to a case variant is refused as ambiguous
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, ExistingAreaClassifier.Classify(LayoutArea.Data, L, new FakeProbe { Names = [PreservedSetMarker.FileName, "HASM-PRESERVED-SET.JSON"], Marker = MarkerFor(LayoutArea.Data) }, Journal()));
    }

    [Fact]
    public void N5_settings_guard_refinements()
    {
        string? C(string json) => SettingsContentGuard.Check(Encoding.UTF8.GetBytes(json));
        // false positives that are now accepted
        foreach (var key in new[] { "CookieName", "TokenLifetimeMinutes", "PrimaryKey", "KeyRingPath", "ForeignKey", "TokenEndpoint" })
            Assert.Null(C($$"""{ "{{key}}": "v" }"""));
        foreach (var value in new[] { "hasm-11111111-2222-3333-4444-555555555555-prod", "a-very-long-host-label-without-any-dots-at-all-in-it", "11111111-2222-3333-4444-555555555555", "reports.example.org" })
            Assert.Null(C($$"""{ "x": "{{value}}" }"""));
        // false negatives that are now refused
        foreach (var key in new[] { "Pin", "Auth", "ConnStr", "Pass", "AccessToken", "Token", "CookieSecret", "p\u200Bassword", "pas\u00ADsword", "Pa-ss_wo.rd", "KeyRing" })
            Assert.Equal("settings_secret_like_key", C($$"""{ "{{key}}": "v" }"""));
        foreach (var value in new[] { "Pass=x", "pass = x", "pin=1234", "Pass\u200B=x", "Pass\u200Bword=x", "0123456789abcdef0123456789abcdef", "Qm9vYXJkMTIzNDVBYmNEZWY5", "AbCdEfGh1234567890IjKlMn" })
            Assert.Equal("settings_secret_like_value", C($$"""{ "x": "{{value}}" }"""));
        Assert.Null(C("""{ "bypass": "x=1", "Path": "C:\\Users\\bypass=1" }""")); // "bypass=" is not "pass="
    }
}
