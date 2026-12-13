using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Sales;
using Xunit;

namespace Hasm.Infrastructure.Tests;

// LW-M2 / Phase 3.17 R5: credit and debit note skeletons (TEST composition only, no journal, remaining-amount cap).
public class CreditNoteSkeletonTests
{
    private static readonly Guid Party = Guid.NewGuid();
    private static NoteOriginal Orig(decimal open = 100m, decimal issued = 0m, CommercialStatus st = CommercialStatus.Approved, string type = SalesDocumentTypes.SalesInvoice, string cur = "JOD", Guid? party = null) =>
        new(type, st, party ?? Party, cur, open, issued);
    private static NoteDraft Credit(decimal amount, string cur = "JOD", Guid? party = null) => new(ReceivableNoteTypes.CreditNote, party ?? Party, cur, amount);

    [Fact] public void Credit_note_equal_to_the_remaining_amount_is_accepted() => Assert.Null(NoteCapRule.Check(Credit(100m), Orig()));
    [Fact] public void Credit_note_above_the_remaining_amount_is_refused_as_over_credit() => Assert.Equal(NoteCapRule.ExceedsRemaining, NoteCapRule.Check(Credit(100.0001m), Orig()));
    [Fact] public void Partial_credit_note_is_accepted() => Assert.Null(NoteCapRule.Check(Credit(0.01m), Orig()));

    [Fact]
    public void Sum_of_partial_notes_cannot_exceed_the_original()
    {
        Assert.Null(NoteCapRule.Check(Credit(40m), Orig(100m, 0m)));
        Assert.Null(NoteCapRule.Check(Credit(35m), Orig(100m, 40m)));
        Assert.Null(NoteCapRule.Check(Credit(25m), Orig(100m, 75m)));
        Assert.Equal(NoteCapRule.ExceedsRemaining, NoteCapRule.Check(Credit(0.01m), Orig(100m, 100m)));
        Assert.Equal(NoteCapRule.ExceedsRemaining, NoteCapRule.Check(Credit(25.01m), Orig(100m, 75m)));
    }

    [Fact]
    public void Remaining_is_never_negative_and_follows_open_amount_after_allocations()
    {
        Assert.Equal(0m, NoteCapRule.Remaining(Orig(10m, 30m)));
        Assert.Equal(60m, NoteCapRule.Remaining(Orig(60m, 0m)));   // R1 open amount already nets allocations (a 40 receipt on a 100 invoice leaves 60)
        Assert.Equal(NoteCapRule.ExceedsRemaining, NoteCapRule.Check(Credit(60.01m), Orig(60m)));
    }

    [Fact] public void Fully_settled_original_takes_no_credit_note() => Assert.Equal(NoteCapRule.AmountInvalid, NoteCapRule.Check(Credit(0m), Orig(0m)));
    [Fact] public void Credit_note_against_a_fully_settled_original_is_over_credit() => Assert.Equal(NoteCapRule.ExceedsRemaining, NoteCapRule.Check(Credit(1m), Orig(0m)));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Non_positive_amounts_are_refused(int amount)
    {
        Assert.Equal(NoteCapRule.AmountInvalid, NoteCapRule.Check(Credit(amount), Orig()));
        Assert.Equal(NoteCapRule.AmountInvalid, NoteCapRule.Check(new NoteDraft(ReceivableNoteTypes.DebitNote, Party, "JOD", amount), Orig()));
    }

    [Fact] public void Cross_party_note_is_refused() => Assert.Equal(NoteCapRule.PartyMismatch, NoteCapRule.Check(Credit(1m, party: Guid.NewGuid()), Orig()));
    [Fact] public void Empty_party_is_refused() => Assert.Equal(NoteCapRule.PartyMismatch, NoteCapRule.Check(Credit(1m, party: Guid.Empty), Orig(party: Guid.Empty)));
    [Fact] public void Cross_currency_note_is_refused_and_no_rate_is_applied() => Assert.Equal(NoteCapRule.CurrencyMismatch, NoteCapRule.Check(Credit(1m, "USD"), Orig()));
    [Fact] public void Currency_comparison_ignores_case_and_padding() => Assert.Null(NoteCapRule.Check(Credit(1m, " jod "), Orig()));
    [Fact] public void Blank_currency_is_refused() => Assert.Equal(NoteCapRule.CurrencyMismatch, NoteCapRule.Check(Credit(1m, ""), Orig()));
    [Fact] public void Missing_original_is_refused() => Assert.Equal(NoteCapRule.OriginalMissing, NoteCapRule.Check(Credit(1m), null));

    [Theory]
    [InlineData(CommercialStatus.Draft)]
    [InlineData(CommercialStatus.Submitted)]
    [InlineData(CommercialStatus.Rejected)]
    [InlineData(CommercialStatus.Cancelled)]
    public void Only_an_approved_original_takes_a_note(CommercialStatus status) =>
        Assert.Equal(NoteCapRule.OriginalNotApproved, NoteCapRule.Check(Credit(1m), Orig(st: status)));

    [Theory]
    [InlineData("sales_order")]
    [InlineData("quotation")]
    [InlineData("sales_return")]
    [InlineData("credit_note")]
    [InlineData("purchase_order")]
    public void Only_a_sales_invoice_is_a_valid_original(string type) => Assert.Equal(NoteCapRule.OriginalTypeNotAllowed, NoteCapRule.Check(Credit(1m), Orig(type: type)));

    [Fact] public void Unknown_note_type_is_refused() => Assert.Equal(NoteCapRule.TypeNotSupported, NoteCapRule.Check(new NoteDraft("sales_return", Party, "JOD", 1m), Orig()));
    [Fact] public void Inconsistent_original_amounts_are_refused() => Assert.Equal(NoteCapRule.OriginalInvalid, NoteCapRule.Check(Credit(1m), Orig(-1m)));

    [Fact]
    public void Debit_note_requires_link_party_and_currency_and_is_capped_by_the_remaining_amount_per_Q_R4_default()
    {
        Assert.Equal(NoteCapRule.ExceedsRemaining, NoteCapRule.Check(new NoteDraft(ReceivableNoteTypes.DebitNote, Party, "JOD", 1_000m), Orig(10m)));
        Assert.Null(NoteCapRule.Check(new NoteDraft(ReceivableNoteTypes.DebitNote, Party, "JOD", 10m), Orig(10m)));
        Assert.Equal(NoteCapRule.PartyMismatch, NoteCapRule.Check(new NoteDraft(ReceivableNoteTypes.DebitNote, Guid.NewGuid(), "JOD", 1m), Orig()));
        Assert.Equal(NoteCapRule.CurrencyMismatch, NoteCapRule.Check(new NoteDraft(ReceivableNoteTypes.DebitNote, Party, "USD", 1m), Orig()));
        Assert.Equal(NoteCapRule.OriginalMissing, NoteCapRule.Check(new NoteDraft(ReceivableNoteTypes.DebitNote, Party, "JOD", 1m), null));
    }

    [Fact]
    public void Exact_decimal_boundary_is_not_subject_to_floating_point_error()
    {
        Assert.Null(NoteCapRule.Check(Credit(0.3m), Orig(0.6m, 0.3m)));
        Assert.Equal(NoteCapRule.ExceedsRemaining, NoteCapRule.Check(Credit(0.30000001m), Orig(0.6m, 0.3m)));
    }

    [Fact]
    public void Composition_declares_both_types_with_role_None_and_only_invoice_to_note_amends_links()
    {
        Assert.Equal(["credit_note", "debit_note"], ReceivableNoteTypes.All);
        Assert.All(ReceivableNoteComposition.Roles, r => Assert.Equal(PhysicalRole.None, r.Role));
        Assert.Equal(2, ReceivableNoteComposition.LinkPairs.Count);
        Assert.All(ReceivableNoteComposition.LinkPairs, p => { Assert.Equal("sales_invoice", p.From); Assert.Equal(CommercialLinkKind.Amends, p.Kind); });
    }

    [Fact]
    public void Test_composition_registry_accepts_the_pairs_and_a_registry_without_them_refuses()
    {
        var types = new[] { SalesDocumentTypes.SalesInvoice, ReceivableNoteTypes.CreditNote, ReceivableNoteTypes.DebitNote };
        var test = new CommercialDocumentTypeRegistry(types, ReceivableNoteComposition.LinkPairs, null, [.. ReceivableNoteComposition.Roles, (SalesDocumentTypes.SalesInvoice, PhysicalRole.None)]);
        Assert.True(test.IsLinkAllowed("sales_invoice", "credit_note", CommercialLinkKind.Amends));
        Assert.True(test.IsLinkAllowed("sales_invoice", "debit_note", CommercialLinkKind.Amends));
        Assert.False(test.IsLinkAllowed("credit_note", "sales_invoice", CommercialLinkKind.Amends));
        Assert.Equal(PhysicalRole.None, test.RoleOf("credit_note"));
        var production = new CommercialDocumentTypeRegistry([]);
        Assert.False(production.IsRegistered("credit_note") || production.IsRegistered("debit_note"));
    }

    [Fact]
    public void No_production_file_registers_a_note_type_and_the_receivables_note_code_has_no_journal_or_posting()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var sep = Path.DirectorySeparatorChar;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root!, "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")))
        {
            if (Path.GetFileName(file) == "CreditNoteSkeleton.cs") continue;
            var text = File.ReadAllText(file);
            Assert.False(text.Contains("ReceivableNoteComposition") || text.Contains("ReceivableNoteTypes") || text.Contains("\"credit_note\"") || text.Contains("\"debit_note\""), $"{Path.GetFileName(file)} names a note type");
        }
        var skeleton = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Receivables", "CreditNoteSkeleton.cs"));
        foreach (var forbidden in new[] { "Journal", "Posting", "Npgsql", "CounterHook", "PostedBusinessTransactionCounter" })
            Assert.DoesNotContain(forbidden, skeleton.Replace("NO journal, NO posting", ""));
    }
}
