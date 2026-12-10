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
    public void Marker_round_trips(LayoutArea area)
    {
        var bytes = PreservedSetMarker.Create(area, SetA, 42, HeadA);
        Assert.True(bytes.Length < PreservedSetMarker.MaxBytes);
        var p = PreservedSetMarker.Parse(bytes);
        Assert.True(p.Ok, p.Code);
        Assert.Equal(new PreservedSetMarker.Marker(1, area == LayoutArea.Data ? "data" : "secrets", SetA.ToString("D"), 42, HeadA), p.Marker);
        Assert.Equal(bytes, PreservedSetMarker.Create(area, SetA, 42, HeadA)); // deterministic
    }

    [Fact]
    public void Marker_creation_refuses_non_canonical_input()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PreservedSetMarker.Create(LayoutArea.Logs, SetA, 1, HeadA));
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
        public byte[]? Marker;
        public bool? DirectoryExists(string path) => Exists;
        public IReadOnlyList<string>? ListEntryNames(string path) => Names;
        public byte[]? ReadFile(string path, int maxBytes) => path.EndsWith(PreservedSetMarker.FileName, StringComparison.Ordinal) ? Marker : null;
    }

    private static InstallJournalHead Journal(string? set = null, long seq = 42, string? head = null) => new(set ?? SetA.ToString("D"), seq, head ?? HeadA);

    [Theory]
    [InlineData(LayoutArea.Data)]
    [InlineData(LayoutArea.Secrets)]
    public void Classifier_decisions(LayoutArea area)
    {
        ExistingContentOutcome C(FakeProbe p, InstallJournalHead? j) => ExistingAreaClassifier.Classify(area, L, p, j);
        var marker = PreservedSetMarker.Create(area, SetA, 42, HeadA);

        Assert.Equal(ExistingContentOutcome.Absent, C(new FakeProbe { Exists = false }, null));
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Exists = null }, Journal())); // unknown is never "absent"
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Names = null }, Journal()));
        Assert.Equal(ExistingContentOutcome.EmptyReuse, C(new FakeProbe { Names = [] }, null));
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Names = ["a.db", "b.bin"] }, Journal()));
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, C(new FakeProbe { Names = [PreservedSetMarker.FileName, "a.db"], Marker = marker }, Journal()));
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, C(new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = marker }, Journal()));
        // journal mismatches: every member, and no journal at all
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = marker }, Journal(set: Guid.NewGuid().ToString("D"))));
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = marker }, Journal(seq: 41)));
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = marker }, Journal(head: new string('b', 64))));
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, C(new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = marker }, null));
        // marker problems are foreign content
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = null }, Journal()));
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = Encoding.UTF8.GetBytes("{}") }, Journal()));
        var other = PreservedSetMarker.Create(area == LayoutArea.Data ? LayoutArea.Secrets : LayoutArea.Data, SetA, 42, HeadA); // the other area's marker copied here
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Names = [PreservedSetMarker.FileName], Marker = other }, Journal()));
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, C(new FakeProbe { Names = ["HASM-PRESERVED-SET.JSON"], Marker = marker }, Journal())); // case variant is not the marker
    }

    [Fact]
    public void Classifier_is_not_applicable_to_other_areas()
    {
        foreach (var a in new[] { LayoutArea.Program, LayoutArea.Config, LayoutArea.Logs, LayoutArea.DataRoot })
            Assert.Equal(ExistingContentOutcome.NotApplicable, ExistingAreaClassifier.Classify(a, L, new FakeProbe(), Journal()));
    }

    private static PathFacts Facts(bool? dir = true, bool? rp = false, bool created = false, bool empty = false, bool? anc = false) => new(dir, rp, created, empty, anc);

    [Fact]
    public void Marker_creation_is_allowed_only_on_fresh_install_in_data_and_secrets_and_never_overwritten()
    {
        foreach (var dir in new[] { L.DataDir, L.SecretsDir })
        {
            var marker = dir + "\\" + PreservedSetMarker.FileName;
            Assert.True(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, marker, Facts(dir: false)).Allowed);
            Assert.False(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, marker, Facts(dir: true)).Allowed); // must be a file
            foreach (var op in new[] { InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall, InstallOperation.FailedInstallRollback })
                Assert.False(PreservationRules.Decide(L, op, PathAction.Create, marker, Facts(dir: false)).Allowed);
            foreach (var op in new[] { InstallOperation.FreshInstall, InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall, InstallOperation.FailedInstallRollback })
            {
                Assert.False(PreservationRules.Decide(L, op, PathAction.Overwrite, marker, Facts(dir: false, created: true)).Allowed);
                Assert.False(PreservationRules.Decide(L, op, PathAction.Remove, marker, Facts(dir: false, created: true, empty: true)).Allowed);
            }
        }
        foreach (var other in new[] { L.LogsDir, L.ConfigDir + "\\" + PreservedSetMarker.FileName, L.DataDir + @"\sub\" + PreservedSetMarker.FileName, L.DataDir + "\\other.json" })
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
                Assert.False(PreservationRules.Decide(L, op, PathAction.Remove, path, Facts(dir: path == license, created: true, empty: true)).Allowed);
            }
        }
        foreach (var other in new[] { L.ConfigDir + @"\appsettings.json", license + @"\entitlement.json", L.ConfigDir + @"\license2", L.SecretsDir + @"\license", L.SecretsDir + @"\key.bin", L.DataDir + @"\" + InstallerWritablePaths.SettingsFileName, L.ConfigDir + @"\sub\" + InstallerWritablePaths.SettingsFileName })
            Assert.False(PreservationRules.Decide(L, InstallOperation.FreshInstall, PathAction.Create, other, Facts(dir: false)).Allowed, other);
        Assert.Equal(4, InstallerWritablePaths.All.Count);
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
        foreach (var key in new[] { "Password", "DbPassword", "secret", "ClientSecret", "PrivateKey", "ApiKey", "api_key", "AccessToken", "Credential", "CertPfx", "Passphrase", "ConnectionString", "ConnectionStrings", "BearerToken", "Cookie" })
        {
            Assert.Equal("settings_secret_like_key", C($$"""{ "{{key}}": "x" }"""));
            Assert.Equal("settings_secret_like_key", C($$"""{ "outer": { "inner": [ { "{{key}}": 1 } ] } }"""));
        }
        foreach (var value in new[] { "Host=db;Password=abc", "host=db;PWD=abc", "-----BEGIN PRIVATE KEY-----", "Bearer abc.def", "AccountKey=zzz", "SharedAccessKey=zzz" })
            Assert.Equal("settings_secret_like_value", C($$"""{ "x": { "y": ["{{value}}"] } }"""));
        Assert.Equal("settings_malformed", C("""{ "a": {"b": {"c": {"d": {"e": {"f": {"g": {"h": {"i": 1}}}}}}}} }"""));
    }
}
