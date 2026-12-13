using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.6 S3 (pure, read-only): audit export format and offline chain verification, with a tamper matrix.</summary>
public class AuditExportTests
{
    private static readonly Guid Company = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset At = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    private sealed class Chain
    {
        public InMemoryAuditKeyRing Keys = new("k1", Enumerable.Repeat((byte)7, 32).ToArray());
        public AuditStream Stream;
        public List<AuditRecord> Records = [];
        public Chain(AuditStream stream, int n, long startSeq = 1, byte[]? prev = null)
        {
            Stream = stream;
            var p = prev ?? AuditCanonical.GenesisHash(stream.Key);
            for (var i = 0; i < n; i++)
            {
                var r = AuditCanonical.Seal(new AuditRecord(stream.Key, startSeq + i, Guid.NewGuid(), 1_700_000_000_000_000L + i * 1000, (short)(1 + i % 5), stream.CompanyId, Guid.NewGuid(), i % 2 == 0 ? Guid.NewGuid() : null, null, i == 1 ? 42 : null, i % 3 == 0 ? "detail é \"q\" " + i : null, 1, "k1", p, [], []), Keys.GetActive());
                Records.Add(r); p = r.Hash;
            }
        }
        public string Export() => AuditExport.Write(Stream, Records, At);
        public string Head => Convert.ToHexString(Records[^1].Hash).ToLowerInvariant();
    }

    private static AuditStream Biz => AuditStream.ForBusiness(Company);

    [Fact]
    public void A_complete_export_with_keys_and_an_anchor_is_verified()
    {
        var c = new Chain(Biz, 6); var x = c.Export();
        var r = AuditExportVerifier.Verify(x, c.Keys, Biz, c.Head);
        Assert.Equal(AuditVerdict.Verified, r.Verdict); Assert.Equal(6, r.Count); Assert.Equal((1L, 6L), (r.FirstSeq, r.LastSeq)); Assert.Equal(c.Head, r.HeadHash);
        Assert.Empty(r.Findings);
    }

    [Fact]
    public void Without_keys_or_without_an_anchor_the_result_is_incomplete_never_verified()
    {
        var c = new Chain(Biz, 3); var x = c.Export();
        Assert.Equal(AuditVerdict.Incomplete, AuditExportVerifier.Verify(x, null, Biz, c.Head).Verdict);
        var noAnchor = AuditExportVerifier.Verify(x, c.Keys, Biz, null);
        Assert.Equal(AuditVerdict.Incomplete, noAnchor.Verdict); Assert.Contains(noAnchor.Findings, f => f.Code == "head_not_anchored");
        var wrongKey = new InMemoryAuditKeyRing("other");
        var km = AuditExportVerifier.Verify(x, wrongKey, Biz, c.Head);
        Assert.Equal(AuditVerdict.Incomplete, km.Verdict); Assert.Contains(km.Findings, f => f.Code == "key_missing");
    }

    [Fact]
    public void Verification_is_deterministic_and_never_mutates_its_input()
    {
        var c = new Chain(Biz, 4); var x = c.Export(); var copy = string.Copy(x);
        Assert.Equal(x, c.Export());
        var a = AuditExportVerifier.Verify(x, c.Keys, Biz, c.Head); var b = AuditExportVerifier.Verify(x, c.Keys, Biz, c.Head);
        Assert.Equal(a.Verdict, b.Verdict); Assert.Equal(copy, x);
    }

    [Fact]
    public void Editing_any_record_field_fails_verification()
    {
        var c = new Chain(Biz, 4); var x = c.Export();
        var lines = x.Split('\n');
        foreach (var field in new[] { "seq", "eventId", "occurredMicros", "eventType", "companyId", "actorUserId", "detail", "keyId", "prevHash", "hash", "mac", "formatVersion" })
        {
            var tampered = lines.ToArray();
            var m = Regex.Match(tampered[2], "\"" + field + "\":(\"[^\"]*\"|null)");
            Assert.True(m.Success, field);
            var inner = m.Groups[1].Value;
            var repl = inner == "null" ? "\"x\"" : inner.Length > 2 ? inner[..^2] + (inner[^2] == 'a' ? 'b' : 'a') + "\"" : "\"9\"";
            tampered[2] = tampered[2].Replace(m.Value, "\"" + field + "\":" + repl);
            var r = AuditExportVerifier.Verify(string.Join('\n', tampered), c.Keys, Biz, c.Head);
            Assert.Equal(AuditVerdict.Failed, r.Verdict); // including formatVersion: an unsupported format can hide a content change, so it is never merely Incomplete
        }
    }

    [Fact]
    public void A_rehashed_record_without_the_key_is_caught_by_the_mac_and_the_link()
    {
        var c = new Chain(Biz, 4);
        var forgedKeys = new InMemoryAuditKeyRing("k1", Enumerable.Repeat((byte)9, 32).ToArray()); // attacker does not hold the real key
        var forged = AuditCanonical.Seal(c.Records[1] with { Detail = "forged" }, forgedKeys.GetActive());
        var list = c.Records.ToList(); list[1] = forged;
        var x = AuditExport.Write(c.Stream, [list[0], forged], At); // consistent export of 2 forged records
        var r = AuditExportVerifier.Verify(x, c.Keys, Biz, c.Head);
        Assert.Equal(AuditVerdict.Failed, r.Verdict);
        Assert.Contains(r.Findings, f => f.Code == "mac_invalid");
        // hash-only (no keys) cannot see a consistent forgery, but the anchor does
        var nokeys = AuditExportVerifier.Verify(x, null, Biz, c.Head);
        Assert.Equal(AuditVerdict.Failed, nokeys.Verdict); Assert.Contains(nokeys.Findings, f => f.Code == "anchor_mismatch_possible_truncation_or_rewrite");
    }

    [Fact]
    public void Deleting_inserting_reordering_or_duplicating_records_fails()
    {
        var c = new Chain(Biz, 5); var lines = c.Export().Split('\n'); // [manifest, r1..r5, ""]
        string J(IEnumerable<string> l) => string.Join('\n', l);
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(J(lines.Where((_, i) => i != 3)), c.Keys, Biz, c.Head).Verdict); // delete middle
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(J(lines.Take(5).Append("")), c.Keys, Biz, c.Head).Verdict); // truncate the tail (manifest unchanged)
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(J(lines.Take(3).Append(lines[3]).Append(lines[3]).Concat(lines.Skip(4))), c.Keys, Biz, c.Head).Verdict); // duplicate
        var sw = lines.ToArray(); (sw[2], sw[3]) = (sw[3], sw[2]);
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(J(sw), c.Keys, Biz, c.Head).Verdict);
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(J(lines.Take(1).Concat(lines.Skip(2))), c.Keys, Biz, c.Head).Verdict); // drop the first
    }

    [Fact]
    public void Coherent_truncation_with_a_rewritten_manifest_is_caught_by_the_anchor_only()
    {
        var c = new Chain(Biz, 5);
        var shorter = AuditExport.Write(c.Stream, c.Records.Take(3).ToList(), At); // an honest-looking shorter export
        var noAnchor = AuditExportVerifier.Verify(shorter, c.Keys, Biz, null);
        Assert.Equal(AuditVerdict.Incomplete, noAnchor.Verdict);
        var anchored = AuditExportVerifier.Verify(shorter, c.Keys, Biz, c.Head);
        Assert.Equal(AuditVerdict.Failed, anchored.Verdict);
    }

    [Fact]
    public void Manifest_tampering_is_detected_for_every_field()
    {
        var c = new Chain(Biz, 3); var lines = c.Export().Split('\n');
        foreach (var field in new[] { "stream", "firstSeq", "lastSeq", "count", "startPrevHash", "headHash", "recordsSha256", "format", "exportedAt" })
        {
            var m = Regex.Match(lines[0], "\"" + field + "\":\"([^\"]*)\"");
            var v = m.Groups[1].Value; var ix = field == "exportedAt" ? v.Length - 2 : v.Length - 1; var nv = v[..ix] + (v[ix] == '1' ? '2' : '1') + v[(ix + 1)..];
            var t = lines.ToArray(); t[0] = lines[0].Replace(m.Value, "\"" + field + "\":\"" + nv + "\"");
            var r = AuditExportVerifier.Verify(string.Join('\n', t), c.Keys, Biz, c.Head);
            if (field == "exportedAt") { Assert.NotEqual(AuditVerdict.Failed, r.Verdict); continue; } // metadata only; not part of any chain claim
            Assert.Equal(AuditVerdict.Failed, r.Verdict);
        }
    }

    [Fact]
    public void Another_streams_rows_or_a_wrong_expected_stream_are_refused()
    {
        var c = new Chain(Biz, 3); var other = new Chain(AuditStream.ForBusiness(Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002")), 3);
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(c.Export(), c.Keys, other.Stream, c.Head).Verdict);
        Assert.Throws<ArgumentException>(() => AuditExport.Write(c.Stream, [c.Records[0], other.Records[1]], At));
        // splice a foreign record line into a valid export
        var lines = c.Export().Split('\n'); var foreign = AuditExport.Write(other.Stream, other.Records, At).Split('\n');
        var t = lines.ToArray(); t[3] = foreign[2];
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(string.Join('\n', t), c.Keys, Biz, c.Head).Verdict);
    }

    [Fact]
    public void Writing_refuses_gaps_and_broken_links_and_the_system_stream_works()
    {
        var c = new Chain(Biz, 4);
        Assert.Throws<ArgumentException>(() => AuditExport.Write(c.Stream, [c.Records[0], c.Records[2]], At));
        Assert.Throws<ArgumentException>(() => AuditExport.Write(c.Stream, [c.Records[0], c.Records[1] with { PrevHash = new byte[32] }], At));
        var s = new Chain(AuditStream.System, 2);
        Assert.Equal(AuditVerdict.Verified, AuditExportVerifier.Verify(s.Export(), s.Keys, AuditStream.System, s.Head).Verdict);
    }

    [Fact]
    public void A_partial_export_starting_after_genesis_is_verifiable_with_a_note_and_a_wrong_genesis_fails()
    {
        var c = new Chain(Biz, 6); var partial = AuditExport.Write(c.Stream, c.Records.Skip(3).ToList(), At);
        var r = AuditExportVerifier.Verify(partial, c.Keys, Biz, c.Head);
        Assert.Equal(AuditVerdict.Verified, r.Verdict); Assert.Contains(r.Findings, f => f.Code == "export_starts_after_genesis");
        var badGenesis = new Chain(Biz, 3, 1, new byte[32]);
        var rb = AuditExportVerifier.Verify(badGenesis.Export(), badGenesis.Keys, Biz, badGenesis.Head);
        Assert.Equal(AuditVerdict.Failed, rb.Verdict); Assert.Contains(rb.Findings, f => f.Code == "genesis_mismatch");
    }

    [Fact]
    public void Empty_export_round_trips_and_malformed_input_is_failed_not_thrown()
    {
        var empty = AuditExport.Write(Biz, [], At);
        Assert.Equal(AuditVerdict.Incomplete, AuditExportVerifier.Verify(empty, null, Biz, null).Verdict);
        Assert.Equal(AuditVerdict.Verified, AuditExportVerifier.Verify(empty, new InMemoryAuditKeyRing(), Biz, Convert.ToHexString(AuditCanonical.GenesisHash(Biz.Key)).ToLowerInvariant()).Verdict);
        foreach (var bad in new string?[] { null, "", "\n", "{}\n", "not json\n", "{\"format\":1}\n", new string('x', 10) })
            Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(bad, null).Verdict);
        var c = new Chain(Biz, 2); var x = c.Export();
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(x.TrimEnd('\n'), c.Keys, Biz, c.Head).Verdict); // missing final newline
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(x.Replace("\n", "\r\n"), c.Keys, Biz, c.Head).Verdict);
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(x + "\n", c.Keys, Biz, c.Head).Verdict); // extra empty line
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(x.Replace("\"seq\":\"1\"", "\"seq\":\"01\""), c.Keys, Biz, c.Head).Verdict); // non-canonical
    }

    [Fact]
    public void Zero_record_export_is_never_verified_without_keys_and_content_change_plus_unsupported_format_fails()
    {
        var empty = AuditExport.Write(Biz, [], At); var genesis = Convert.ToHexString(AuditCanonical.GenesisHash(Biz.Key)).ToLowerInvariant();
        var noKeys = AuditExportVerifier.Verify(empty, null, Biz, genesis);
        Assert.Equal(AuditVerdict.Incomplete, noKeys.Verdict); Assert.Contains(noKeys.Findings, f => f.Code == "macs_not_checked_no_keys");
        Assert.Equal(AuditVerdict.Verified, AuditExportVerifier.Verify(empty, new InMemoryAuditKeyRing(), Biz, genesis).Verdict);
        // a zero-record export whose head is not the genesis hash cannot be Verified
        var c = new Chain(Biz, 3); var afterGenesis = AuditExport.Write(Biz, [], At).Replace(genesis, Convert.ToHexString(c.Records[2].Hash).ToLowerInvariant());
        Assert.NotEqual(AuditVerdict.Verified, AuditExportVerifier.Verify(afterGenesis, c.Keys, Biz, Convert.ToHexString(c.Records[2].Hash).ToLowerInvariant()).Verdict);
        // L6: change a record's content AND set an unsupported formatVersion (hash field kept so the links hold, manifest recomputed)
        var tampered = c.Records.ToList(); tampered[1] = tampered[1] with { Detail = "changed", FormatVersion = 9 };
        var x = AuditExport.Write(Biz, tampered, At);
        var r = AuditExportVerifier.Verify(x, c.Keys, Biz, c.Head);
        Assert.Equal(AuditVerdict.Failed, r.Verdict); Assert.Contains(r.Findings, f => f.Code == "unsupported_format");
        Assert.Equal(AuditVerdict.Failed, AuditExportVerifier.Verify(x, null, Biz, c.Head).Verdict);
    }

    [Fact]
    public void Findings_are_bounded_and_carry_codes_never_details()
    {
        var c = new Chain(Biz, 150); var lines = c.Export().Split('\n');
        for (var i = 2; i < lines.Length - 1; i++) lines[i] = lines[i].Replace("\"keyId\":\"k1\"", "\"keyId\":\"k1\"").Replace("\"mac\":\"", "\"mac\":\"0");
        var r = AuditExportVerifier.Verify(string.Join('\n', lines), c.Keys, Biz, c.Head);
        Assert.Equal(AuditVerdict.Failed, r.Verdict); Assert.True(r.Findings.Count <= AuditExportVerifier.MaxReportedFindings);
        Assert.All(r.Findings, f => Assert.DoesNotContain("detail", f.Message));
        var withSecret = new Chain(Biz, 1); withSecret.Records[0] = AuditCanonical.Seal(withSecret.Records[0] with { Detail = "SECRET-DETAIL-123" }, withSecret.Keys.GetActive());
        var tampered = withSecret.Export().Replace("SECRET-DETAIL-123", "SECRET-DETAIL-124");
        Assert.All(AuditExportVerifier.Verify(tampered, withSecret.Keys, Biz, withSecret.Head).Findings, f => Assert.DoesNotContain("SECRET", f.Message));
    }

    [Fact]
    public void Export_verifier_never_touches_a_database_or_the_filesystem_and_is_wired_only_through_AuditExportCommands()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "src", "backend", "Hasm.slnx"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var src = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Audit", "AuditExport.cs"));
        var code = Regex.Replace(src, @"//[^\n]*", "");
        foreach (var banned in new[] { "Npgsql", "File.", "Directory.", "Process.", "HttpClient", "DELETE", "UPDATE ", "Socket", "WebRequest", "Environment.", "FileStream", "FileInfo" }) Assert.DoesNotContain(banned, code);
        var re = new Regex(@"\b(AuditExport|AuditExportVerifier|AuditExportReport)\b"); var sep = Path.DirectorySeparatorChar;
        var hits = Directory.EnumerateFiles(Path.Combine(root!, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains(sep + "obj" + sep) && !p.Contains(sep + "bin" + sep) && !p.EndsWith("AuditExport.cs"))
            .Where(p => re.IsMatch(File.ReadAllText(p))).Select(p => Path.GetRelativePath(Path.Combine(root!, "src", "backend"), p).Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal).ToList();
        // Phase 4.6 S3b: the ONLY production caller is the offline command layer (audit-export, audit-export-verify, audit-copy); an exact list, so any new caller fails this test and needs review
        Assert.Equal(["Hasm.Infrastructure/Audit/AuditExportCommands.cs"], hits);
    }
}
