using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>N2-T2: the in-memory design store is at parity with the 0077 candidate: immutable contiguous versions, a version only on an enabled design, names change only with a new version, body/hash/schema checks, never deleted.</summary>
public class ReportDesignStoreVersioningTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _co = Guid.NewGuid(), _owner = Guid.NewGuid();
    private readonly InMemoryReportDesignStore _s = new();

    private static ReportDesignBody Body(string en = "Mine", string ar = "تصميمي", string baseId = "general-ledger", int schema = 1) =>
        new(schema, baseId, ar, en, new Dictionary<string, string> { ["from"] = "2026-01-01" }, [new DesignColumn("number")]);

    private static (string Json, string Hash) Canon(ReportDesignBody b) { var j = ReportDesignCodec.Canonical(b); return (j, ReportDesignCodec.Sha256(j)); }
    private async Task<ReportDesignHeader> Create(ReportDesignBody? b = null) { var body = b ?? Body(); var (j, h) = Canon(body); return (await _s.CreateAsync(_co, _owner, body, j, h, T0, default)).Item1; }
    private Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> Add(Guid id, int rev, ReportDesignBody? b = null)
    { var body = b ?? Body(); var (j, h) = Canon(body); return _s.AddVersionAsync(_co, id, rev, body, j, h, _owner, T0, default); }
    private static string Rule(Exception e) => ((ReportDesignStoreRuleViolationException)e).Rule;

    [Fact] public async Task Create_starts_at_revision_one_version_one_private_enabled()
    {
        var h = await Create();
        Assert.Equal((1, 1, false, ReportDesignVisibility.Private), (h.Revision, h.CurrentVersion, h.Disabled, h.Visibility));
        var v = (await _s.GetVersionAsync(_co, h.Id, null, default))!; Assert.Equal(1, v.Number); Assert.Equal(_owner, v.AuthorUserId);
    }

    [Fact] public async Task Versions_are_contiguous_and_the_header_always_names_the_highest()
    {
        var h = await Create(); var rev = h.Revision;
        for (var i = 2; i <= 6; i++)
        {
            var r = await Add(h.Id, rev); Assert.True(r.IsOk); rev = r.Value.Header.Revision;
            Assert.Equal(i, r.Value.Version.Number); Assert.Equal(i, r.Value.Header.CurrentVersion);
            var all = await _s.ListVersionsAsync(_co, h.Id, default);
            Assert.Equal(Enumerable.Range(1, i), all.Select(x => x.Number)); Assert.Equal(all.Max(x => x.Number), (await _s.GetAsync(_co, h.Id, default))!.CurrentVersion);
        }
    }

    [Fact] public async Task Stale_revision_is_refused_with_the_current_revision()
    {
        var h = await Create(); Assert.True((await Add(h.Id, 1)).IsOk);
        var stale = await Add(h.Id, 1);
        Assert.Equal("stale_revision", stale.Code); Assert.Equal(2, stale.CurrentRevision); Assert.Equal(2, (await _s.ListVersionsAsync(_co, h.Id, default)).Count);
    }

    [Fact] public async Task A_disabled_design_takes_no_new_version_until_re_enabled()
    {
        var h = await Create();
        var d = (await _s.SetDisabledAsync(_co, h.Id, 1, true, default)).Value!;
        var refused = await Add(h.Id, d.Revision);
        Assert.Equal("design_disabled", refused.Code); Assert.Single(await _s.ListVersionsAsync(_co, h.Id, default));
        var e = (await _s.SetDisabledAsync(_co, h.Id, d.Revision, false, default)).Value!;
        Assert.True((await Add(h.Id, e.Revision)).IsOk);
    }

    [Fact] public async Task Names_change_only_together_with_a_new_version_and_other_changes_keep_them()
    {
        var h = await Create(); var shared = (await _s.SetVisibilityAsync(_co, h.Id, 1, ReportDesignVisibility.Company, default)).Value!;
        Assert.Equal((h.NameAr, h.NameEn, 1), (shared.NameAr, shared.NameEn, shared.CurrentVersion)); Assert.Equal(2, shared.Revision);
        var r = (await Add(h.Id, shared.Revision, Body(en: "Renamed", ar: "جديد"))).Value;
        Assert.Equal(("جديد", "Renamed", 2), (r.Header.NameAr, r.Header.NameEn, r.Header.CurrentVersion));
        Assert.Equal(ReportDesignVisibility.Company, r.Header.Visibility); Assert.Equal(h.OwnerUserId, r.Header.OwnerUserId);
    }

    [Fact] public async Task Base_definition_and_owner_never_change()
    {
        var h = await Create();
        var e = await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => Add(h.Id, 1, Body(baseId: "trial-balance")));
        Assert.Equal("owner_base_definition_never_change", e.Rule); Assert.Single(await _s.ListVersionsAsync(_co, h.Id, default));
    }

    [Fact] public async Task Stored_versions_are_immutable_copies()
    {
        var h = await Create(); await Add(h.Id, 1);
        var snapshot = await _s.ListVersionsAsync(_co, h.Id, default);   // a snapshot, not a live view
        await Add(h.Id, 2);
        Assert.Equal(2, snapshot.Count); Assert.Equal(3, (await _s.ListVersionsAsync(_co, h.Id, default)).Count);
        var v1 = (await _s.GetVersionAsync(_co, h.Id, 1, default))!; Assert.Equal(v1, (await _s.ListVersionsAsync(_co, h.Id, default))[0]);   // version 1 unchanged by later versions
        Assert.Null(await _s.GetVersionAsync(_co, h.Id, 4, default));
    }

    [Fact] public async Task Other_company_sees_nothing_and_cannot_write()
    {
        var h = await Create(); var other = Guid.NewGuid(); var (j, hash) = Canon(Body());
        Assert.Null(await _s.GetAsync(other, h.Id, default)); Assert.Null(await _s.GetVersionAsync(other, h.Id, null, default));
        Assert.Empty(await _s.ListAsync(other, default)); Assert.Empty(await _s.ListVersionsAsync(other, h.Id, default));
        Assert.Equal(ConfigStatus.NotFound, (await _s.AddVersionAsync(other, h.Id, 1, Body(), j, hash, _owner, T0, default)).Status);
        Assert.Equal(ConfigStatus.NotFound, (await _s.SetDisabledAsync(other, h.Id, 1, true, default)).Status);
        Assert.Equal(ConfigStatus.NotFound, (await _s.SetVisibilityAsync(other, h.Id, 1, ReportDesignVisibility.Company, default)).Status);
    }

    [Fact] public async Task Body_hash_must_be_the_sha256_of_the_body()
    {
        var b = Body(); var (j, _) = Canon(b);
        Assert.Equal(ReportDesignStoreRules.HashDerived, Rule(await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => _s.CreateAsync(_co, _owner, b, j, new string('0', 64), T0, default))));
        Assert.Equal(ReportDesignStoreRules.HashDerived, Rule(await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => _s.CreateAsync(_co, _owner, b, j, ReportDesignCodec.Sha256(j).ToUpperInvariant(), T0, default))));   // lower-case hex only
        Assert.Empty(await _s.ListAsync(_co, default));
    }

    [Fact] public async Task Body_must_be_a_json_object_of_two_to_65536_octets_with_schema_one()
    {
        var b = Body(); var (j, _) = Canon(b);
        string R(Func<Task> f) => Rule(Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(f).GetAwaiter().GetResult());
        Assert.Equal(ReportDesignStoreRules.BodyObject, R(() => _s.CreateAsync(_co, _owner, b, "[1,2]", ReportDesignCodec.Sha256("[1,2]"), T0, default)));
        Assert.Equal(ReportDesignStoreRules.BodyObject, R(() => _s.CreateAsync(_co, _owner, b, "not json", ReportDesignCodec.Sha256("not json"), T0, default)));
        Assert.Equal(ReportDesignStoreRules.BodySize, R(() => _s.CreateAsync(_co, _owner, b, "", ReportDesignCodec.Sha256(""), T0, default)));
        Assert.Equal(ReportDesignStoreRules.BodySize, R(() => _s.CreateAsync(_co, _owner, b, "1", ReportDesignCodec.Sha256("1"), T0, default)));
        var big = "{\"a\":\"" + new string('x', 65536) + "\"}";
        Assert.Equal(ReportDesignStoreRules.BodySize, R(() => _s.CreateAsync(_co, _owner, b, big, ReportDesignCodec.Sha256(big), T0, default)));
        var edge = "{\"a\":\"" + new string('x', 65536 - 8) + "\"}";   // exactly 65536 octets
        Assert.Equal(65536, System.Text.Encoding.UTF8.GetByteCount(edge));
        Assert.True((await _s.CreateAsync(_co, _owner, b, edge, ReportDesignCodec.Sha256(edge), T0, default)).Item1.Revision == 1);
        var b2 = Body(schema: 2); var (j2, h2) = Canon(b2);
        Assert.Equal(ReportDesignStoreRules.SchemaVersionOne, R(() => _s.CreateAsync(_co, _owner, b2, j2, h2, T0, default)));
    }

    [Theory]
    [InlineData("")] [InlineData(" x")] [InlineData("x ")]
    public async Task Names_must_be_trimmed_and_not_empty(string name)
    {
        Assert.Equal(ReportDesignStoreRules.NamesBounds, Rule(await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => Create(Body(en: name)))));
        Assert.Equal(ReportDesignStoreRules.NamesBounds, Rule(await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => Create(Body(ar: name)))));
    }

    [Fact] public async Task Name_length_boundary_is_120()
    {
        Assert.True((await Create(Body(en: new string('n', 120)))).CurrentVersion == 1);
        Assert.Equal(ReportDesignStoreRules.NamesBounds, Rule(await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => Create(Body(en: new string('n', 121))))));
        Assert.Equal(ReportDesignStoreRules.NamesBounds, Rule(await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => Create(Body(baseId: new string('b', 201))))));
    }

    [Fact] public async Task A_rejected_version_leaves_header_and_versions_unchanged()
    {
        var h = await Create(); var b = Body(); var (j, _) = Canon(b);
        await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => _s.AddVersionAsync(_co, h.Id, 1, b, j, new string('a', 64), _owner, T0, default));
        Assert.Equal(h, await _s.GetAsync(_co, h.Id, default)); Assert.Single(await _s.ListVersionsAsync(_co, h.Id, default));
    }

    [Fact] public async Task Designs_are_never_deleted()
    {
        var h = await Create();
        Assert.Equal(ReportDesignStoreRules.NeverDeleted, Assert.Throws<ReportDesignStoreRuleViolationException>(() => _s.Delete(h.Id)).Rule);
        Assert.NotNull(await _s.GetAsync(_co, h.Id, default));
    }

    [Fact] public async Task Parallel_new_versions_on_one_revision_exactly_one_wins_and_numbers_stay_contiguous()
    {
        var h = await Create();
        var res = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Add(h.Id, 1))));
        Assert.Equal(1, res.Count(r => r.IsOk)); Assert.Equal(11, res.Count(r => r.Code == "stale_revision"));
        var numbers = (await _s.ListVersionsAsync(_co, h.Id, default)).Select(v => v.Number).ToArray();
        Assert.Equal(new[] { 1, 2 }, numbers);
    }

    [Fact] public async Task List_is_ordered_and_scoped_to_the_company()
    {
        await Create(Body(en: "B")); await Create(Body(en: "A"));
        var otherCo = Guid.NewGuid(); var b = Body(en: "Z"); var (j, hash) = Canon(b); await _s.CreateAsync(otherCo, _owner, b, j, hash, T0, default);
        var names = (await _s.ListAsync(_co, default)).Select(x => x.NameEn).ToArray();
        Assert.Equal(new[] { "A", "B" }, names);
    }
}
