using Hasm.Infrastructure.Updates;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.4 preflight checks 5 (database part), 6 and 7: pure evaluators, fail closed.</summary>
public sealed class UpdateLivePreflightChecksTests
{
    private static RoleFacts Role(string n = "rt", bool login = true, int limit = -1, string[]? m = null, bool su = false, bool cdb = false, bool crole = false, bool inh = true, bool repl = false, bool rls = false)
        => new(n, login, limit, su, cdb, crole, inh, repl, rls, m ?? []);
    private static string[] Codes(UpdatePreflightReport r) => r.Findings.Select(f => f.Code + ":" + f.Tag).ToArray();

    [Fact]
    public void Identical_roles_pass_regardless_of_membership_order() =>
        Assert.True(UpdateRoleSnapshotCheck.Compare([Role(m: ["a", "b"]), Role("r2")], [Role("r2"), Role(m: ["b", "a"])]).Ok);

    [Fact]
    public void Each_attribute_change_is_refused()
    {
        var b = new[] { Role() };
        foreach (var changed in new[] { Role(login: false), Role(limit: 5), Role(su: true), Role(cdb: true), Role(crole: true), Role(inh: false), Role(repl: true), Role(rls: true), Role(m: ["x"]) })
            Assert.Equal(["role_changed_by_update:rt"], Codes(UpdateRoleSnapshotCheck.Compare(b, [changed])));
    }

    [Fact]
    public void Dropped_and_created_roles_are_refused()
    {
        Assert.Equal(["role_changed_by_update:rt"], Codes(UpdateRoleSnapshotCheck.Compare([Role()], [])));
        Assert.Equal(["role_changed_by_update:new"], Codes(UpdateRoleSnapshotCheck.Compare([Role()], [Role(), Role("new")])));
    }

    [Fact]
    public void Missing_blank_or_duplicate_snapshot_input_is_refused()
    {
        Assert.False(UpdateRoleSnapshotCheck.Compare(null, [Role()]).Ok);
        Assert.False(UpdateRoleSnapshotCheck.Compare([Role()], null).Ok);
        Assert.False(UpdateRoleSnapshotCheck.Compare([Role(" ")], [Role(" ")]).Ok);
        Assert.False(UpdateRoleSnapshotCheck.Compare([Role(), Role()], [Role(), Role()]).Ok);
        Assert.False(UpdateRoleSnapshotCheck.Compare([Role(m: [""])], [Role(m: [""])]).Ok);
        Assert.Equal(["role_changed_by_update:rt", "role_changed_by_update:RT"], Codes(UpdateRoleSnapshotCheck.Compare([Role()], [Role("RT")])));
    }

    [Fact]
    public void Admin_privileges_are_required_and_unknown_fails_closed()
    {
        Assert.True(UpdateAdminPrivilegeCheck.Evaluate(new(true, true)).Ok);
        Assert.Equal(["admin_cannot_create_database:admin"], Codes(UpdateAdminPrivilegeCheck.Evaluate(new(false, true))));
        Assert.Equal(["admin_cannot_create_role:admin"], Codes(UpdateAdminPrivilegeCheck.Evaluate(new(true, false))));
        Assert.Equal(2, UpdateAdminPrivilegeCheck.Evaluate(new(false, false)).Findings.Count);
        Assert.Equal(["admin_privileges_unknown:admin"], Codes(UpdateAdminPrivilegeCheck.Evaluate(null)));
    }

    private static SpaceFacts Space(long payload = 10, long install = 10, long? host = 30, string? ack = null, params (string, long)[] dbs)
        => new((dbs.Length == 0 ? [("system", 10L), ("c1", 20L)] : dbs).Select(d => new DatabaseSize(d.Item1, d.Item2)).ToList(), payload, install, host, ack);

    [Fact]
    public void Exactly_enough_space_passes_and_one_byte_less_is_refused()
    {
        Assert.True(UpdateSpaceCheck.Evaluate(Space()).Ok);
        Assert.Equal(["install_space_insufficient:install"], Codes(UpdateSpaceCheck.Evaluate(Space(install: 9))));
        Assert.Equal(["db_space_insufficient:database"], Codes(UpdateSpaceCheck.Evaluate(Space(host: 29))));
    }

    [Fact]
    public void Invisible_database_host_space_needs_an_acknowledgement_and_a_visible_shortfall_ignores_it()
    {
        Assert.Equal(["db_space_unconfirmed:database"], Codes(UpdateSpaceCheck.Evaluate(Space(host: null))));
        Assert.Equal(["db_space_unconfirmed:database"], Codes(UpdateSpaceCheck.Evaluate(Space(host: null, ack: "  "))));
        Assert.True(UpdateSpaceCheck.Evaluate(Space(host: null, ack: "free space confirmed on db host")).Ok);
        Assert.Equal(["db_space_insufficient:database"], Codes(UpdateSpaceCheck.Evaluate(Space(host: 1, ack: "yes"))));
    }

    [Fact]
    public void Invalid_or_overflowing_facts_are_refused()
    {
        Assert.Equal(["space_facts_invalid:space"], Codes(UpdateSpaceCheck.Evaluate(null)));
        Assert.False(UpdateSpaceCheck.Evaluate(Space(payload: -1)).Ok);
        // A negative free-space fact is invalid input, not an ordinary shortfall (the code must say so).
        Assert.Equal(["space_facts_invalid:space"], Codes(UpdateSpaceCheck.Evaluate(Space(install: -1))));
        Assert.Equal(["space_facts_invalid:space"], Codes(UpdateSpaceCheck.Evaluate(Space(host: -1))));
        Assert.False(UpdateSpaceCheck.Evaluate(Space(dbs: [("a", -1)])).Ok);
        Assert.False(UpdateSpaceCheck.Evaluate(Space(dbs: [("a", 1), ("a", 1)])).Ok);
        Assert.False(UpdateSpaceCheck.Evaluate(Space(dbs: [(" ", 1)])).Ok);
        Assert.Equal(["space_facts_invalid:space"], Codes(UpdateSpaceCheck.Evaluate(Space(host: long.MaxValue, dbs: [("a", long.MaxValue), ("b", 1)]))));
    }

    [Fact]
    public void A_symlink_component_keeps_the_existing_folders_below_the_link()
    {
        var work = Path.Combine(Path.GetTempPath(), "hasm-rrep-" + Guid.NewGuid().ToString("N"));
        try
        {
            var real = Path.Combine(work, "real");
            Directory.CreateDirectory(Path.Combine(real, "sub", "deeper"));
            var link = Path.Combine(work, "link");
            try { Directory.CreateSymbolicLink(link, real); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return; }
            var resolved = UpdateLivePreflightReader.ResolveRealExistingPath(Path.Combine(link, "sub", "deeper", "missing"));
            Assert.Equal(Path.GetFullPath(Path.Combine(real, "sub", "deeper")), resolved);
        }
        finally { try { Directory.Delete(work, true); } catch (IOException) { } }
    }
}
