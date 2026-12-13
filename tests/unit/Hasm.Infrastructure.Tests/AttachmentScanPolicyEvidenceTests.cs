using Hasm.Infrastructure.Attachments;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Owner decision option A (2026-12-13, customer-managed malware protection): with scanning switched off, an attachment without a scan row is served (as NOT scanned) only when its upload audit event records the scan policy
/// (<c>scan=off</c> or <c>scan=clean</c>); a LEGACY upload event (written before the scan policy existed, no <c>scan=</c> field) is not evidence, so legacy files stay refused (Q3=B). These tests pin the persisted
/// detail format and the matching rule the download gate uses.
/// </summary>
public sealed class AttachmentScanPolicyEvidenceTests
{
    private static readonly Guid Record = Guid.Parse("0123456789abcdef0123456789abcdef");

    [Theory]
    [InlineData("off")]
    [InlineData("clean")]
    public void An_upload_stored_under_the_scan_policy_is_recognised(string tag)
    {
        var detail = AttachmentService.UploadAuditDetail("local_party", Record, 25, "0011223344556677", false, tag);
        Assert.Equal($"attachment uploaded kind=local_party record=0123456789abcdef0123456789abcdef size=25 sha256=0011223344556677 sensitive=False scan={tag}", detail);   // persisted text: the format never changes
        Assert.True(AttachmentService.IsStoredUnderScanPolicy(detail));
        Assert.True(AttachmentService.IsStoredUnderScanPolicy(AttachmentService.UploadAuditDetail("inventory_item", Record, 9, "withheld", true, tag)));
    }

    [Theory]
    [InlineData("attachment uploaded kind=local_party record=0123456789abcdef0123456789abcdef size=25 sha256=0011223344556677 sensitive=False")]   // legacy: the code before the scan policy
    [InlineData("attachment uploaded kind=local_party record=0123456789abcdef0123456789abcdef size=25 sha256=withheld sensitive=True")]
    [InlineData("attachment uploaded kind=local_party record=0123456789abcdef0123456789abcdef size=25 sha256=0011223344556677 sensitive=False scan=refused")]   // never a stored row, never evidence
    [InlineData("attachment uploaded kind=local_party size=25 sensitive=False scan=offline")]
    [InlineData("attachment uploaded kind=local_party size=25 sensitive=False scan=off ")]
    [InlineData("attachment uploaded kind=local_party size=25 sensitive=False scan=OFF")]
    [InlineData("attachment refused by the malware policy infected signature=x scan=off")]                                                     // another event's text never counts
    [InlineData("scan=off")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_else_is_not_evidence_and_the_file_stays_legacy(string? detail) => Assert.False(AttachmentService.IsStoredUnderScanPolicy(detail));

    [Fact]
    public void A_served_attachment_is_scanned_unless_marked_otherwise()
    {
        var view = new AttachmentView(Guid.NewGuid(), "local_party", Record, "a.pdf", "application/pdf", 1, "00", false, false, null, 1, DateTimeOffset.UnixEpoch);
        Assert.False(new AttachmentContent(view, [1]).Unscanned);                                                     // the default is positive scan evidence; only the option-A path sets it
        Assert.True(new AttachmentContent(view, [1], Unscanned: true).Unscanned);
        Assert.Equal("scanned", new AttachmentContent(view, [1]).ScanMarker);
        Assert.Equal("not-scanned", new AttachmentContent(view, [1], Unscanned: true).ScanMarker);
        Assert.Equal("released", new AttachmentContent(view, [1], Released: true).ScanMarker);                       // an approved release is never reported as an ordinary pass (review L-4)
    }

    [Fact]
    public void The_evidence_memo_keeps_positive_and_negative_answers_per_company_and_attachment_and_stays_bounded()
    {
        var memo = new ScanPolicyEvidenceMemo(3);
        Guid c1 = Guid.NewGuid(), c2 = Guid.NewGuid(), a = Guid.NewGuid(), b = Guid.NewGuid();
        Assert.False(memo.TryGet(c1, a, out _));
        memo.Set(c1, a, true); memo.Set(c1, b, false);
        Assert.True(memo.TryGet(c1, a, out var pos) && pos);
        Assert.True(memo.TryGet(c1, b, out var neg) && !neg);                                                          // a negative (legacy) answer is remembered too (review M-1)
        Assert.False(memo.TryGet(c2, a, out _));                                                                      // never across companies
        memo.Set(c2, a, false);
        Assert.True(memo.TryGet(c2, a, out var other) && !other);
        Assert.True(memo.TryGet(c1, a, out pos) && pos);
        Assert.Equal(3, memo.Count);
        memo.Set(c2, b, true);                                                                                        // full: emptied, then the new answer is stored (answers are re-read, never guessed)
        Assert.Equal(1, memo.Count);
        Assert.False(memo.TryGet(c1, a, out _));
        Assert.True(memo.TryGet(c2, b, out var kept) && kept);
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScanPolicyEvidenceMemo(0));
    }
}
