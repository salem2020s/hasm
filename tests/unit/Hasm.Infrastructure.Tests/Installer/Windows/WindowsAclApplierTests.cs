using System.Buffers.Binary;
using Hasm.Infrastructure.Installer;
using AceType = Hasm.Infrastructure.Installer.AceType;
using Hasm.Infrastructure.Installer.Windows;
using Xunit;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>Q-L22: <see cref="WindowsAclApplier"/> and the pure <see cref="WinAclCodec"/> over the in-memory seam: protected DACL plus owner apply with canonical read-back, one test per guarantee (mutation-checked).</summary>
public sealed class WindowsAclApplierTests
{
    private const string Dir = @"C:\hasm\data";
    private static readonly InstallLayout Layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;
    private static string ServiceSid => Layout.ServiceAccountSid!;      // derived from the service name for the virtual account, so it is known before the service exists

    private static readonly Dictionary<string, string> Sids = new(StringComparer.OrdinalIgnoreCase)
    {
        [@"NT AUTHORITY\SYSTEM"] = "S-1-5-18", [@"BUILTIN\Administrators"] = "S-1-5-32-544", [@"BUILTIN\Users"] = "S-1-5-32-545", [@"NT SERVICE\HASM"] = ServiceSid, ["Everyone"] = "S-1-1-0",
    };

    private static string? Resolve(string p) => AclPrincipals.IsSid(p) ? p : Sids.TryGetValue(p, out var s) ? s : null;

    private static (WindowsAclApplier Sut, FakeWinFs Fs) Make()
    {
        var fs = new FakeWinFs(); fs.Tree(@"C:\hasm"); fs.Dir(Dir);
        return (new WindowsAclApplier(fs, Resolve), fs);
    }

    [Fact]
    public void Every_planned_area_applies_and_reads_back_compliant_against_the_policy()
    {
        foreach (var area in AclPolicy.RequiredAreas)
        {
            var (sut, _) = Make();
            var plan = AclPlan.For(area, Layout);
            Assert.True(sut.Apply(Dir, plan), area.ToString());
            var read = sut.Read(Dir);
            Assert.NotNull(read);
            Assert.True(AclPolicy.Evaluate(area, read, Layout).Compliant, area + ": " + AclPolicy.Evaluate(area, read, Layout).Render());
        }
    }

    [Fact]
    public void Apply_sets_the_owner_and_protects_the_dacl_and_read_returns_sids_and_the_protection_flag()
    {
        var (sut, _) = Make();
        Assert.True(sut.Apply(Dir, AclPlan.For(LayoutArea.Secrets, Layout)));
        var r = sut.Read(Dir)!;
        Assert.Equal("S-1-5-32-544", r.Owner); Assert.True(r.InheritanceProtected);
        Assert.All(r.Entries, e => { Assert.True(AclPrincipals.IsSid(e.Principal)); Assert.False(e.Inherited); Assert.Equal(AceType.Allow, e.Type); });
        Assert.Contains(r.Entries, e => e.Principal == ServiceSid); Assert.Contains(r.Entries, e => e.Principal == "S-1-5-18");
    }

    [Fact]
    public void Apply_replaces_what_was_there_nothing_of_the_previous_dacl_survives()
    {
        var (sut, _) = Make();
        Assert.True(sut.Apply(Dir, new DirectoryAcl("S-1-5-32-544", true, [new AclEntry("Everyone", AceType.Allow, AclPlan.RightsFor(AclLevel.Full), AceInheritance.All)])));
        Assert.Contains(sut.Read(Dir)!.Entries, e => e.Principal == "S-1-1-0");
        Assert.True(sut.Apply(Dir, AclPlan.For(LayoutArea.Config, Layout)));
        Assert.DoesNotContain(sut.Read(Dir)!.Entries, e => e.Principal == "S-1-1-0");
    }

    [Fact]
    public void Apply_refuses_what_it_cannot_apply_exactly_and_changes_nothing()
    {
        var (sut, fs) = Make();
        fs.File(@"C:\hasm\file"); fs.Link(@"C:\hasm\lk", Dir); fs.Dir(@"C:\hasm\data\inner");
        var plan = AclPlan.For(LayoutArea.Data, Layout);
        Assert.False(sut.Apply(@"C:\hasm\file", plan));                                           // a file
        Assert.False(sut.Apply(@"C:\hasm\lk", plan));                                             // a link itself
        Assert.False(sut.Apply(@"C:\hasm\lk\inner", plan));                                       // below a link (resolved elsewhere)
        Assert.False(sut.Apply(@"C:\hasm\missing", plan));
        Assert.False(sut.Apply(@"relative", plan));
        Assert.False(sut.Apply(Dir, plan with { Owner = null }));                                  // no owner
        Assert.False(sut.Apply(Dir, plan with { InheritanceProtected = false }));                  // unprotected plan
        Assert.False(sut.Apply(Dir, plan with { Entries = [] }));                                  // an empty DACL would lock everybody out
        Assert.False(sut.Apply(Dir, plan with { Entries = [.. plan.Entries, new AclEntry("Unknown\\Nobody", AceType.Allow, AceRights.Read, AceInheritance.All)] }));   // unresolvable principal
        Assert.False(sut.Apply(Dir, plan with { Entries = [new AclEntry("S-1-5-18", AceType.Allow, AceRights.None, AceInheritance.All)] }));                          // an entry that grants nothing
        Assert.False(sut.Apply(Dir, plan with { Entries = [new AclEntry("S-1-5-18", AceType.Allow, AceRights.Read, AceInheritance.All, Inherited: true)] }));       // an inherited entry cannot be written
        Assert.Null(fs.Nodes[Dir].Sd); Assert.Null(fs.Nodes[@"C:\hasm\file"].Sd);
        fs.FailWriteSecurity = true; Assert.False(sut.Apply(Dir, plan));
    }

    [Fact]
    public void Read_is_null_for_anything_it_cannot_judge()
    {
        var (sut, fs) = Make();
        fs.File(@"C:\hasm\file"); fs.Link(@"C:\hasm\lk", Dir);
        Assert.Null(sut.Read(Dir));                                                                // no descriptor yet
        Assert.True(sut.Apply(Dir, AclPlan.For(LayoutArea.Data, Layout)));
        Assert.NotNull(sut.Read(Dir));
        Assert.Null(sut.Read(@"C:\hasm\file")); Assert.Null(sut.Read(@"C:\hasm\lk")); Assert.Null(sut.Read(@"C:\hasm\gone")); Assert.Null(sut.Read("x"));
        fs.FailReadSecurity = true; Assert.Null(sut.Read(Dir));
        fs.FailReadSecurity = false; fs.Nodes[Dir].Sd = [1, 2, 3]; Assert.Null(sut.Read(Dir));       // garbage descriptor
        fs.NullFinalPath = true; Assert.Null(sut.Read(Dir));
    }

    // ---- codec ----
    private static byte[] Ace(byte type, byte flags, int mask, string sid)
    {
        var b = WinAclCodec.SidBytes(sid)!; var a = new byte[8 + b.Length]; a[0] = type; a[1] = flags;
        BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(2), (ushort)a.Length); BinaryPrimitives.WriteInt32LittleEndian(a.AsSpan(4), mask); b.CopyTo(a, 8); return a;
    }

    private static byte[] Acl(params byte[][] aces)
    {
        var size = 8 + aces.Sum(a => a.Length); var acl = new byte[size]; acl[0] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(acl.AsSpan(2), (ushort)size); BinaryPrimitives.WriteUInt16LittleEndian(acl.AsSpan(4), (ushort)aces.Length);
        var q = 8; foreach (var a in aces) { a.CopyTo(acl, q); q += a.Length; }
        return acl;
    }

    private static byte[] Descriptor(bool protect, params byte[][] aces) => WinAclCodec.BuildDescriptor(WinAclCodec.SidBytes("S-1-5-32-544")!, Acl(aces.Length == 0 ? [Ace(0, 3, 0x1F01FF, "S-1-5-18")] : aces), protect);

    [Fact]
    public void Decode_reads_owner_protection_ace_kinds_and_inheritance()
    {
        var d = WinAclCodec.Decode(Descriptor(true))!;
        Assert.Equal("S-1-5-32-544", d.Owner); Assert.True(d.InheritanceProtected);
        var e = Assert.Single(d.Entries);
        Assert.Equal("S-1-5-18", e.Principal); Assert.Equal(AceInheritance.All, e.Inheritance); Assert.Equal(AclLevel.Full, e.Level); Assert.False(e.Inherited);
        Assert.False(WinAclCodec.Decode(Descriptor(false))!.InheritanceProtected);
        var two = WinAclCodec.Decode(Descriptor(false, Ace(0, 3, 0x1F01FF, "S-1-5-18"), Ace(1, 0, 0x1, "S-1-1-0"), Ace(0, 0x10 | 3, 0x1, "S-1-5-11")))!;
        Assert.Equal(AceType.Deny, two.Entries[1].Type); Assert.Equal(AceInheritance.ThisFolder, two.Entries[1].Inheritance); Assert.True(two.Entries[2].Inherited);
    }

    [Theory]
    [InlineData("audit")]
    [InlineData("callback")]
    [InlineData("object")]
    [InlineData("no-owner")]
    [InlineData("no-dacl")]
    [InlineData("not-self-relative")]
    [InlineData("truncated")]
    [InlineData("ace-size-short")]
    [InlineData("ace-overruns-acl")]
    [InlineData("count-too-high")]
    [InlineData("count-too-low")]
    [InlineData("bad-sid-revision")]
    [InlineData("empty")]
    public void Decode_returns_null_for_anything_it_cannot_judge_exactly(string kind)
    {
        var good = Descriptor(true, Ace(0, 3, 0x1F01FF, "S-1-5-18"));
        var acl = 20 + 16;
        byte[] d = kind switch
        {
            "audit" => Descriptor(true, Ace(2, 0, 1, "S-1-1-0")),
            "callback" => Descriptor(true, Ace(9, 0, 1, "S-1-1-0")),
            "object" => Descriptor(true, Ace(5, 0, 1, "S-1-1-0")),
            "no-owner" => Mut(good, x => BinaryPrimitives.WriteUInt32LittleEndian(x.AsSpan(4), 0)),
            "no-dacl" => Mut(good, x => BinaryPrimitives.WriteUInt16LittleEndian(x.AsSpan(2), WinAclCodec.SelfRelative)),
            "not-self-relative" => Mut(good, x => BinaryPrimitives.WriteUInt16LittleEndian(x.AsSpan(2), WinAclCodec.DaclPresent)),
            "truncated" => good[..(good.Length - 5)],
            "ace-size-short" => Mut(good, x => BinaryPrimitives.WriteUInt16LittleEndian(x.AsSpan(acl + 8 + 2), 6)),
            "ace-overruns-acl" => Mut(good, x => BinaryPrimitives.WriteUInt16LittleEndian(x.AsSpan(acl + 8 + 2), 200)),
            "count-too-high" => Mut(good, x => BinaryPrimitives.WriteUInt16LittleEndian(x.AsSpan(acl + 4), 2)),
            "count-too-low" => Mut(good, x => BinaryPrimitives.WriteUInt16LittleEndian(x.AsSpan(acl + 4), 0)),
            "bad-sid-revision" => Mut(good, x => x[20] = 2),
            _ => [],
        };
        Assert.NotNull(WinAclCodec.Decode(good));
        Assert.Null(WinAclCodec.Decode(d));
        Assert.Null(WinAclCodec.Decode(null));
    }

    private static byte[] Mut(byte[] b, Action<byte[]> edit) { var c = (byte[])b.Clone(); edit(c); return c; }

    [Fact]
    public void Sid_strings_and_bytes_round_trip_and_reject_what_is_not_a_revision_1_sid()
    {
        foreach (var s in new[] { "S-1-5-18", "S-1-5-32-544", ServiceSid, "S-1-1-0", "S-1-15-2-1" })
        {
            var d = WinAclCodec.BuildDescriptor(WinAclCodec.SidBytes(s)!, Acl(Ace(0, 3, 1, s)), true);
            Assert.Equal(s, WinAclCodec.Decode(d)!.Owner);
        }
        Assert.Null(WinAclCodec.SidBytes("S-2-5-18")); Assert.Null(WinAclCodec.SidBytes("not a sid")); Assert.Null(WinAclCodec.SidBytes(null));
        Assert.Equal(new byte[] { 1, 1, 0, 0, 0, 0, 0, 5, 0x12, 0, 0, 0 }, WinAclCodec.SidBytes("S-1-5-18"));
    }

    [Fact]
    public void Encode_produces_the_documented_acl_layout_and_the_decode_of_it_is_the_plan()
    {
        var plan = AclPlan.For(LayoutArea.Secrets, Layout);
        var (owner, dacl) = WinAclCodec.Encode(plan, Resolve)!.Value;
        Assert.Equal(2, dacl[0]); Assert.Equal(dacl.Length, BinaryPrimitives.ReadUInt16LittleEndian(dacl.AsSpan(2))); Assert.Equal(plan.Entries.Count, BinaryPrimitives.ReadUInt16LittleEndian(dacl.AsSpan(4)));
        var back = WinAclCodec.Decode(WinAclCodec.BuildDescriptor(owner, dacl, true))!;
        Assert.Equal("S-1-5-32-544", back.Owner); Assert.Equal(plan.Entries.Count, back.Entries.Count);
        for (var i = 0; i < plan.Entries.Count; i++) { Assert.Equal(Resolve(plan.Entries[i].Principal), back.Entries[i].Principal); Assert.Equal(plan.Entries[i].Rights, back.Entries[i].Rights); Assert.Equal(plan.Entries[i].Inheritance, back.Entries[i].Inheritance); }
    }

    [Theory]
    [InlineData(AceInheritance.All)]
    [InlineData(AceInheritance.ThisFolder)]
    [InlineData(AceInheritance.ThisFolder | AceInheritance.Subfolders)]
    [InlineData(AceInheritance.Subfolders | AceInheritance.Files)]
    [InlineData(AceInheritance.Files)]
    public void Inheritance_round_trips_exactly(AceInheritance i) => Assert.Equal(i, WinAclCodec.InheritanceOf(WinAclCodec.FlagsFor(i)));

    [Theory]
    [InlineData(AclLevel.Read)]
    [InlineData(AclLevel.Modify)]
    [InlineData(AclLevel.Full)]
    public void Rights_round_trip_for_every_level_of_a_plan(AclLevel level) => Assert.Equal(AclPlan.RightsFor(level), WinAclCodec.RightsOf(WinAclCodec.MaskFor(AclPlan.RightsFor(level))));

    [Fact]
    public void A_mask_with_a_higher_right_is_never_under_reported_and_generic_bits_expand()
    {
        Assert.True((WinAclCodec.RightsOf(WinAclCodec.WriteDac) & AceRights.ChangePermissions) != 0);
        Assert.True((WinAclCodec.RightsOf(WinAclCodec.WriteOwner) & AceRights.TakeOwnership) != 0);
        Assert.True((WinAclCodec.RightsOf(WinAclCodec.DeleteChild) & AceRights.Delete) != 0);
        Assert.True((WinAclCodec.RightsOf(WinAclCodec.AppendData) & AceRights.Write) != 0);
        Assert.Equal(AceRights.Read | AceRights.Execute | AceRights.Write | AceRights.Delete | AceRights.ChangePermissions | AceRights.TakeOwnership | AceRights.CreateChild, WinAclCodec.RightsOf(WinAclCodec.GenericAll));
        Assert.Equal(AceRights.Read, WinAclCodec.RightsOf(WinAclCodec.GenericRead));
        Assert.Equal(AceRights.None, WinAclCodec.RightsOf(WinAclCodec.ReadControl | WinAclCodec.Synchronize));
    }
}
