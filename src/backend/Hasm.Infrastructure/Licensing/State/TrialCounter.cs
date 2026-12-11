using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Licensing.State;

// Trial counter, PURE logic (design 7.6; owner decisions D-036, D-215, directive 2026-12-11 R-2..R-4). The database realisation is the DRAFT company migration of
// docs/PHASE-4.2-L4A-MIGRATION-AUTHORIZATION-PACKAGE.md (NOT authorized); TrialCounterModel mirrors its statements one to one so the rules are testable without a database.

/// <summary>What a posting call site reports. The NATURE is fixed by the call site (the domain posting method of each document type, 7.6), never by the caller's request or the import channel.</summary>
public enum PostingNature
{
    /// <summary>A unique, user-originated business transaction at its first successful posting (D-215). Counts whatever the channel.</summary>
    BusinessTransaction,
    /// <summary>
    /// A genuine correction or reversal EXPLICITLY LINKED to an already counted transaction (it names that event in <see cref="PostingFact.Corrects"/>; owner decision D-577 / Q-7). It never consumes another Trial
    /// transaction and never refunds the original. Whether the link is to an ALREADY COUNTED event is decided by the counter against its own ledger (<see cref="TrialCounterModel.Apply"/>): a correction whose target
    /// is not a counted event of this company (unknown, not counted, or lost by a restore of an older database) is not a genuine correction of a counted transaction and COUNTS like a new posting.
    /// </summary>
    Correction,
    /// <summary>System-generated entries, replay epochs, automatic compensation, closing entries, technical operations (D-215, SRS 15.6). Never count.</summary>
    SystemGenerated,
    /// <summary>A candidate opening-data posting; excluded ONLY when every criterion of <see cref="OpeningDataFacts"/> holds, otherwise it counts.</summary>
    OpeningData,
    /// <summary>An approved master-data import (chart of accounts, units, groups, items, parties): not a posting, never counts.</summary>
    MasterDataImport,
    /// <summary>Cancellation of a posted transaction: never counts and never refunds a consumed transaction (D-215).</summary>
    Cancellation,
}

/// <summary>The channel through which the posting arrived. It NEVER changes whether a posting counts (an ordinary transaction imported through any path counts, R-3); it is recorded for audit only.</summary>
public enum PostingChannel { UserInterface, Api, Import, RecurringRun, System }

/// <summary>The mechanical facts of "genuine opening-data migration" (design 7.6 [E]); ALL must hold for the exclusion.</summary>
public sealed record OpeningDataFacts(bool ThroughOpeningDataAdapter, bool DocumentTypeIsOpeningBalance, DateOnly DocumentDate, DateOnly CompanyOpeningDate, bool CompanyHasCountedTransaction, bool FirstBatchOfEntityType);

/// <summary>The identity of a countable event: kind + source id (for a commercial chain the chain ROOT id, so delivery + invoice count once, 7.6/D-273).</summary>
public sealed record TrialEventKey(string Kind, string SourceId)
{
    /// <summary>kind <c>[a-z_]{1,40}</c>, source id 1..100 printable ASCII without '|' or control characters (the separator of the chain encoding stays unambiguous; the draft SQL has the same CHECK).</summary>
    public bool IsWellFormed => Kind is { Length: >= 1 and <= 40 } && Kind.All(c => c is >= 'a' and <= 'z' or '_')
        && SourceId is { Length: >= 1 and <= 100 } && SourceId.All(c => c is > ' ' and <= '~' and not '|');
}

public sealed record PostingFact(TrialEventKey Key, PostingNature Nature, PostingChannel Channel, TrialEventKey? Corrects = null, OpeningDataFacts? Opening = null);

public sealed record TrialClassification(bool Counts, string Reason);

/// <summary>Pure classification (D-215 counting semantics, 7.6). Total; anything not provably excluded COUNTS (fail closed against loopholes).</summary>
public static class TrialCountingRules
{
    /// <summary>Reason of a well-formed, linked correction before the counter has checked that its target is an already counted event.</summary>
    public const string LinkedCorrectionCandidate = "linked_correction_candidate";

    public static TrialClassification Classify(PostingFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        switch (fact.Nature)
        {
            case PostingNature.SystemGenerated: return new(false, "system_generated");
            case PostingNature.MasterDataImport: return new(false, "master_data_import");
            case PostingNature.Cancellation: return new(false, "cancellation_no_refund");
            case PostingNature.Correction:
                // a correction must name the event it corrects and must not name itself; a "correction" without a target is an independent transaction and counts (D-215: an independent adjustment counts).
                // "linked_correction_candidate" is NOT yet an exclusion: the counter excludes it only when the target is an already counted event (D-577 Q-7).
                return fact.Corrects is { IsWellFormed: true } t && t != fact.Key ? new(false, LinkedCorrectionCandidate) : new(true, "correction_without_target_counts");
            case PostingNature.OpeningData:
                return IsGenuineOpeningData(fact.Opening) ? new(false, "genuine_opening_data") : new(true, "opening_data_outside_bounds_counts");
            case PostingNature.BusinessTransaction:
                return new(true, "business_transaction");
            default:
                return new(true, "unknown_nature_counts");
        }
    }

    public static bool IsGenuineOpeningData(OpeningDataFacts? o) => o is not null && o.ThroughOpeningDataAdapter && o.DocumentTypeIsOpeningBalance && o.DocumentDate == o.CompanyOpeningDate
        && !o.CompanyHasCountedTransaction && o.FirstBatchOfEntityType;
}

/// <summary>One stored counted event (company table <c>trial_counted_event</c> of the draft).</summary>
public sealed record TrialCountedEvent(long Seq, TrialEventKey Key, DateTimeOffset CountedAt, byte[] PrevHash, byte[] Hash);

/// <summary>The single counter row (company table <c>trial_counter</c> of the draft). N &gt;= Events always (N may be higher after a floor reconciliation).</summary>
public sealed record TrialCounterRow(Guid LineageId, long N, long Events, byte[] HeadHash);

/// <summary>Tamper evidence: an append-only SHA-256 chain over the counted events, anchored in the counter row. Unkeyed by design (the database computes it); it DETECTS edits and deletions by anything short of a recomputation of the whole chain, which the external floors then still bound (residuals in the L4a notes).</summary>
public static class TrialChain
{
    public static readonly byte[] Genesis = new byte[32];

    /// <summary>SHA-256(prev || UTF-8("HASM-TRIAL-EVENT-v1|" lineage "|" seq "|" kind "|" sourceId "|" countedAt)), lineage lower-case hyphenated, countedAt <c>yyyy-MM-ddTHH:mm:ssZ</c>. The draft SQL trigger computes the same bytes.</summary>
    public static byte[] Hash(byte[] prev, Guid lineage, long seq, TrialEventKey key, DateTimeOffset countedAt)
    {
        var text = "HASM-TRIAL-EVENT-v1|" + lineage.ToString("D") + "|" + seq.ToString(CultureInfo.InvariantCulture) + "|" + key.Kind + "|" + key.SourceId + "|" + EntitlementCodec.FormatTime(countedAt);
        var t = Encoding.UTF8.GetBytes(text);
        var b = new byte[prev.Length + t.Length];
        prev.CopyTo(b, 0); t.CopyTo(b, prev.Length);
        return SHA256.HashData(b);
    }

    /// <summary>True only when: seqs are exactly 1..k in order, keys unique and well-formed, every prev/hash recomputes, the counter row's Events = k, its HeadHash = last hash (Genesis when empty) and N &gt;= k.</summary>
    public static bool Verify(TrialCounterRow? row, IReadOnlyList<TrialCountedEvent>? events)
    {
        if (row is null || events is null || row.N < 0 || row.Events != events.Count || row.N < row.Events || row.HeadHash is not { Length: 32 }) return false;
        var prev = Genesis;
        var seen = new HashSet<TrialEventKey>();
        for (var i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e is null || e.Seq != i + 1 || !e.Key.IsWellFormed || !seen.Add(e.Key)) return false;
            if (!CryptographicOperations.FixedTimeEquals(e.PrevHash, prev)) return false;
            var h = Hash(prev, row.LineageId, e.Seq, e.Key, e.CountedAt);
            if (!CryptographicOperations.FixedTimeEquals(e.Hash, h)) return false;
            prev = h;
        }
        return CryptographicOperations.FixedTimeEquals(row.HeadHash, prev);
    }
}

/// <summary>
/// The effective Trial count (7.6 restore/reset resistance): the maximum of the company counter, the recount of stored events, the system-database high-water for the same lineage and the protected local
/// state file's high-water. SRS 17: no cross-database atomicity, so the company database is the atomic authority and the others only ever RAISE the floor. Negative inputs are ignored (treated as absent).
/// </summary>
public static class TrialEffectiveCount
{
    public static long Compute(long companyCounter, long recountedEvents, long? systemHighWater, long? localStateHighWater)
    {
        long m = 0;
        foreach (var v in new long?[] { companyCounter, recountedEvents, systemHighWater, localStateHighWater })
            if (v is { } x && x > m) m = x;
        return m;
    }
}

public enum TrialCountOutcome { Counted, AlreadyCounted, NotCounted, LimitReached, Invalid }

public sealed record TrialCountResult(TrialCountOutcome Outcome, long N, string Code)
{
    /// <summary>Whether the posting may proceed (it is refused, and the whole posting transaction rolls back, only on LimitReached and Invalid).</summary>
    public bool PostingAllowed => Outcome is TrialCountOutcome.Counted or TrialCountOutcome.AlreadyCounted or TrialCountOutcome.NotCounted;
}

/// <summary>
/// In-memory model of the DRAFT company tables and of the exact statement sequence the posting transaction will run (one call = one posting transaction, serialised like the row lock on
/// <c>trial_counter</c>). Monotone: N never decreases, events are never removed or rewritten, the lineage never changes. The statement mirror is listed in the L4a notes.
/// </summary>
public sealed class TrialCounterModel
{
    private readonly object gate = new();
    private readonly List<TrialCountedEvent> events = [];
    private readonly HashSet<TrialEventKey> keys = [];
    private long n;
    private byte[] head = TrialChain.Genesis;

    public TrialCounterModel(Guid lineageId)
    {
        if (lineageId == Guid.Empty) throw new ArgumentException("A lineage id is required.", nameof(lineageId));
        LineageId = lineageId;
    }

    public Guid LineageId { get; }
    public TrialCounterRow Row { get { lock (gate) return new(LineageId, n, events.Count, head); } }
    public IReadOnlyList<TrialCountedEvent> Events { get { lock (gate) return events.ToList(); } }

    /// <summary>
    /// Apply a posting. <paramref name="limit"/> = 100 under Trial rules, null when a licence lifts the limit (the counter keeps counting so usage stays known if the licence is later lost).
    /// <paramref name="floor"/> = the external high-water (system DB, local state file): N is first RAISED to it, so a restored old database continues from the floor, never from its own lower N.
    /// Statements mirrored: (1) UPDATE trial_counter SET n = GREATEST(n, floor); (2a) linked correction: existence check of the TARGET (found: not counted, done; else it counts as a new posting); (2) existence check, else INSERT trial_counted_event (never ON CONFLICT DO NOTHING: the BEFORE INSERT chain trigger fires before the conflict check); (3) if inserted: UPDATE trial_counter SET n = n + 1 WHERE n &lt; limit, no row -> raise (rollback).
    /// </summary>
    public TrialCountResult Apply(PostingFact fact, DateTimeOffset at, long? limit, long floor = 0)
    {
        if (fact is null || fact.Key is null || !fact.Key.IsWellFormed || (fact.Corrects is not null && !fact.Corrects.IsWellFormed) || limit is < 0) return new(TrialCountOutcome.Invalid, Row.N, "trial_event_invalid");
        var c = TrialCountingRules.Classify(fact);
        lock (gate)
        {
            // D-577 Q-7: a linked correction is excluded ONLY when its target is an already counted event of this ledger; otherwise it is a new transaction and counts (no bypass through a fabricated link,
            // an import, an API or a restored older database that lost the original). Mirrored in SQL by an existence check of the target under the same counter row lock.
            if (c.Reason == TrialCountingRules.LinkedCorrectionCandidate)
                c = keys.Contains(fact.Corrects!) ? new(false, "correction_of_counted_event") : new(true, "correction_target_not_counted_counts");
            if (!c.Counts) return new(TrialCountOutcome.NotCounted, n, c.Reason);
            var raised = Math.Max(n, Math.Max(0, floor));          // (1) floor reconciliation, inside the same transaction
            if (keys.Contains(fact.Key)) { n = raised; return new(TrialCountOutcome.AlreadyCounted, n, "already_counted"); }   // (2) idempotent: retries, replays, the same chain root
            if (limit is { } l && raised >= l) return new(TrialCountOutcome.LimitReached, n, "trial_limit_reached");          // (3) no row -> exception -> the whole transaction (including (1) and (2)) rolls back
            var seq = events.Count + 1;
            var countedAt = new DateTimeOffset(at.UtcDateTime.Ticks - at.UtcDateTime.Ticks % TimeSpan.TicksPerSecond, TimeSpan.Zero);
            var h = TrialChain.Hash(head, LineageId, seq, fact.Key, countedAt);
            events.Add(new(seq, fact.Key, countedAt, head, h));
            keys.Add(fact.Key);
            head = h;
            n = raised + 1;
            return new(TrialCountOutcome.Counted, n, c.Reason);
        }
    }

    /// <summary>Startup/restore reconciliation: raise N to the floor (never lower). Returns the new N.</summary>
    public long Reconcile(long floor)
    {
        lock (gate) { if (floor > n) n = floor; return n; }
    }
}
