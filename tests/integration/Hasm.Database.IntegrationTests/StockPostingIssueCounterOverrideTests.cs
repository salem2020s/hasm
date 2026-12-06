using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using CO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using SPE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPostingEvent;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using NO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeObligation;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using AccT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d3-5b (no migration, DORMANT: no production caller passes the override): <c>StockPostingService.PostInWorkAsync</c> accepts an optional <c>IssueCounterOverride</c>. Absent, the posting is unchanged (also pinned by
/// the whole existing stock posting suites); present, the issue journal debits the override account instead of the issue counter K, credits the inventory accounts once, with one movement and one costing; every refusal leaves nothing behind.
/// Disposable cluster only.
/// </summary>
public class StockPostingIssueCounterOverrideTests : NegativeStockTestBase
{
    private CompanyAuditedTransactions Tx => new(Resolver, Audit, Clock);
    private AccountView KcAcc = null!;

    private async Task PrepareOverride()
    {
        await PrepareNegative();
        KcAcc = Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("1401", null, "عداد تجاري", "Commercial issue counter", "asset", null, false, null, null)));
        await ReceiveDoc(Fifo, 10m, 100m, "2026-03-10");                                                      // 10 on hand at 10.00 each
    }

    private async Task<(long Ops, long Entries, long Postings, long Journals, long Events, long Audit, decimal Qty, decimal Value)> Snapshot() =>
        (await Rows(CO.Table), await Rows(EN.Table), await Rows(SP.Table), await Rows(JE.Table), await Rows(SPE.Table), await Rows(Audit_.Table), (await Pos(Fifo)).Quantity, (await Pos(Fifo)).Value);

    private async Task<StockPostingView> PostIssue(StockDocumentView doc, IssueCounterOverride? o) =>
        await Tx.ExecuteAsync(Company.Id, work => Posting.PostInWorkAsync(work, Admin.Id, doc.Id, doc.Revision, null, default, o));

    private async Task<string> Refusal(StockDocumentView doc, IssueCounterOverride o)
    {
        var e = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => PostIssue(doc, o));
        return e.Message;
    }

    private async Task<List<(Guid Account, decimal Debit, decimal Credit)>> JournalLines(StockPostingView v) =>
        [.. (await Journal.GetAsync(Company.Id, v.JournalEntryId!.Value))!.Lines.OrderByDescending(l => l.BaseDebit).ThenBy(l => l.AccountId).Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit))];

    [PostgresFact]
    public async Task Without_an_override_the_journal_and_the_audit_event_are_exactly_those_of_the_public_posting()
    {
        await PrepareOverride();
        var d1 = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 2)));
        var d2 = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 2)));
        var s0 = await Snapshot();
        var a = Ok(await Post(d1));                                                                            // the public entry
        var s1 = await Snapshot();
        var b = await PostIssue(d2, null);                                                                     // the in-work entry with the parameter explicitly null
        var s2 = await Snapshot();
        Assert.Equal(s1.Audit - s0.Audit, s2.Audit - s1.Audit);                                                // the same number of audit events
        Assert.Equal([(CogsAcc.Id, 20m, 0m), (StockAcc.Id, 0m, 20m)], await JournalLines(a));
        Assert.Equal(await JournalLines(a), await JournalLines(b));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.Detail} LIKE '%issue_counter_override%'"));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {StockPostingAuditEvents.Posted} AND {Audit_.Detail} LIKE '%type=2 value=20 accounting=pending'"));
    }

    [PostgresFact]
    public async Task With_an_override_the_journal_debits_it_credits_inventory_once_and_there_is_one_movement_and_one_costing()
    {
        await PrepareOverride();
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 4)));
        var before = await Snapshot();
        var v = await PostIssue(doc, new IssueCounterOverride(KcAcc.Id, "commercial_issue_counter"));
        Assert.Equal([(KcAcc.Id, 40m, 0m), (StockAcc.Id, 0m, 40m)], await JournalLines(v));                     // K (CogsAcc) is not touched
        var j = (await Journal.GetAsync(Company.Id, v.JournalEntryId!.Value))!;
        Assert.True(j.Balanced);
        var after = await Snapshot();
        Assert.Equal((before.Ops + 1, before.Entries + 1, before.Postings + 1, before.Journals + 1, before.Events + 1, before.Audit + 3, 6m, 60m), after);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {CO.Table} WHERE {CO.Key} = '{StockPostingService.KeyOf(doc.Id)}'"));
        Assert.Equal(40m, v.TotalValue);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.Detail} LIKE '%issue_counter_override={KcAcc.Id}%reason=commercial_issue_counter%'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task An_override_account_that_fails_the_K_class_rule_is_refused_before_anything_is_written()
    {
        await PrepareOverride();
        var group = Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("1400", null, "مجموعة", "Group", "asset", null, true, null, null)));
        var inactive = Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("1402", null, "معطل", "Inactive", "asset", null, false, null, null)));
        Ok(await Chart.DeactivateAsync(Admin.Id, Company.Id, inactive.Id, inactive.Revision));
        var liability = Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("2402", null, "التزام", "Liability", "liability", null, false, null, null)));
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 4)));
        var before = await Snapshot();
        foreach (var bad in new[] { Guid.NewGuid(), group.Id, inactive.Id, liability.Id, StockAcc.Id, CogsAcc.Id, GoodsAcc.Id, AdjAcc.Id, OblAcc.Id, VarAcc.Id })   // missing (also: another company's account), group, inactive, not asset, inventory, K, receipt counter, adjustment counter, O, V
        {
            Assert.Equal(IssueClearingRefusals.IssueCounterOverrideInvalid, await Refusal(doc, new IssueCounterOverride(bad, "r")));
            Assert.Equal(before, await Snapshot());
        }
        Assert.Equal(StockDocStatus.Approved, (StockDocStatus)(await Docs.GetAsync(Company.Id, doc.Id))!.Status);
        Ok(await Post(doc));                                                                                   // the document still posts, once, without the override
    }

    [PostgresFact]
    public async Task A_receipt_with_an_override_is_refused_and_a_malformed_override_throws_before_the_savepoint()
    {
        await PrepareOverride();
        var receipt = await Approved(Receipt(W1, "2026-03-12", L(Fifo, Pcs, 1)));
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 1)));
        var before = await Snapshot();
        var e = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => Tx.ExecuteAsync(Company.Id, work => Posting.PostInWorkAsync(work, Admin.Id, receipt.Id, receipt.Revision, Amounts(5m), default, new IssueCounterOverride(KcAcc.Id, "r"))));
        Assert.Equal(IssueClearingRefusals.IssueCounterOverrideInvalid, e.Message);
        await Assert.ThrowsAsync<ArgumentException>(() => PostIssue(doc, new IssueCounterOverride(Guid.Empty, "r")));
        await Assert.ThrowsAsync<ArgumentException>(() => PostIssue(doc, new IssueCounterOverride(KcAcc.Id, " ")));
        foreach (var bad in new[] { "a b", "x=y", "a\nb", "ab\n", "UPPER", "" }) await Assert.ThrowsAsync<ArgumentException>(() => PostIssue(doc, new IssueCounterOverride(KcAcc.Id, bad)));
        await Assert.ThrowsAsync<ArgumentException>(() => PostIssue(doc, new IssueCounterOverride(KcAcc.Id, new string('x', IssueCounterOverride.MaxReasonLength + 1))));
        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task The_negative_stock_variant_with_an_override_is_refused_as_cogs_issue_source_unreadable_and_writes_nothing()
    {
        await PrepareOverride();
        await ReceiveDoc(Avg, 3m, 15m, "2026-03-10");
        var doc = await Exceptional(Avg, 10m, "2026-03-12");                                                   // 3 covered, 7 uncovered: the approved exception
        var before = (await Snapshot(), await NegCounts());
        Assert.Equal(IssueClearingRefusals.IssueSourceUnreadable, await Refusal(doc, new IssueCounterOverride(KcAcc.Id, "r")));
        Assert.Equal(before, (await Snapshot(), await NegCounts()));
        // without the override the very same document posts as before (today's behaviour is unchanged)
        var p = await PostIssue(doc, null);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {NO.Table}"));
        Assert.Equal(CogsAcc.Id, (await JournalLines(p))[0].Account);
    }

    [PostgresFact]
    public async Task A_replay_by_the_key_posts_nothing_twice_and_ignores_the_second_override()
    {
        await PrepareOverride();
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 4)));
        var first = await PostIssue(doc, new IssueCounterOverride(KcAcc.Id, "r"));
        var after = await Snapshot();
        // a replay writes nothing, so the caller's own audit append (as the invoice approval does) is what ends the transaction
        async Task<StockPostingView> Replay(IssueCounterOverride? o) => await Tx.ExecuteAsync(Company.Id, async work =>
        {
            var v = await Posting.PostInWorkAsync(work, Admin.Id, doc.Id, doc.Revision, null, default, o);
            await work.AppendAuditAsync(new AuditEventData(1999, ActorUserId: Admin.Id, Detail: "caller append"));
            return v;
        });
        var again = await Replay(new IssueCounterOverride(KcAcc.Id, "r"));
        var other = await Replay(null);
        after = after with { Audit = after.Audit + 2 };
        Assert.True(again.Replayed && other.Replayed);
        Assert.Equal((first.Id, first.CostOperationId, first.JournalEntryId), (again.Id, again.CostOperationId, again.JournalEntryId));
        Assert.Equal(first.JournalEntryId, other.JournalEntryId);
        Assert.Equal(after, await Snapshot());
        Assert.Equal(KcAcc.Id, (await JournalLines(first))[0].Account);
    }

    [PostgresFact]
    public async Task A_forced_failure_after_the_journal_rolls_back_movement_costing_journal_and_audit()
    {
        await PrepareOverride();
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 4)));
        await Sql("CREATE FUNCTION zz_forced_failure() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'forced failure' USING ERRCODE = 'P0001'; END $$;" +
                  $" CREATE TRIGGER zz_forced_failure BEFORE INSERT ON {Audit_.Table} FOR EACH ROW WHEN (NEW.{Audit_.EventType} = {StockPostingAuditEvents.Posted}) EXECUTE FUNCTION zz_forced_failure();");   // the posted-audit event is written AFTER the journal
        var before = await Snapshot();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => PostIssue(doc, new IssueCounterOverride(KcAcc.Id, "r")));
        Assert.Equal(before, await Snapshot());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{StockPostingService.KeyOf(doc.Id)}'"));
        Assert.Equal((6m + 4m, 100m), (before.Qty, before.Value));
    }

    [PostgresFact]
    public async Task Concurrent_postings_of_two_documents_with_the_same_override_both_post_exactly_once()
    {
        await PrepareOverride();
        var d1 = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 2)));
        var d2 = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 3)));
        var views = await Task.WhenAll(PostIssue(d1, new IssueCounterOverride(KcAcc.Id, "r")), PostIssue(d2, new IssueCounterOverride(KcAcc.Id, "r")));
        Assert.All(views, v => Assert.False(v.Replayed));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {SP.Table} WHERE {SP.DocumentId} IN ('{d1.Id}', '{d2.Id}')"));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} IN ('{StockPostingService.KeyOf(d1.Id)}', '{StockPostingService.KeyOf(d2.Id)}')"));
        Assert.Equal(KcAcc.Id, (await JournalLines(views[0]))[0].Account);
        Assert.Equal(KcAcc.Id, (await JournalLines(views[1]))[0].Account);
        var pos = await Pos(Fifo);
        Assert.Equal((5m, 50m), (pos.Quantity, pos.Value));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task A_configuration_saved_while_the_posting_waits_on_a_position_lock_is_refused_not_booked_against_accounts_nobody_judged()
    {
        await PrepareOverride();
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 4)));
        var before = await Snapshot();
        var version = (await Acc.GetAsync(Company.Id, null)).Version!.VersionNo;
        await using var holder = new Npgsql.NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await holder.OpenAsync();
        await using var htx = await holder.BeginTransactionAsync();
        await using (var lk = new Npgsql.NpgsqlCommand($"SELECT 1 FROM {PO.Table} WHERE {PO.ItemId} = '{Fifo.Id}' AND {PO.WarehouseId} = '{W1.Id}' FOR UPDATE", holder, htx)) await lk.ExecuteNonQueryAsync();
        var posting = Task.Run(() => PostIssue(doc, new IssueCounterOverride(KcAcc.Id, "r")));                  // validated against the current configuration, then blocked in costing on the position lock
        for (var i = 0; i < 200 && await Sql<long>("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND datname = current_database()") == 0; i++) await Task.Delay(100);
        Assert.True(await Sql<long>("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND datname = current_database()") > 0, "the posting never reached the position lock");
        Assert.False(posting.IsCompleted);
        // a new configuration makes the override account the inventory account: booking it would debit and credit the same account. PKG-FIN-04 (D-464): the service save of that configuration is refused while the item on hand
        // resolves to another account (and waits for the lock this posting holds), so the version is written directly, as a writer that bypasses the service would: the posting's own re-check stays covered
        await Sql($"INSERT INTO {V.Table} ({V.Id}, {V.VersionNo}, {V.CreatedAtUtc}, {V.CreatedBy}, {V.Note}, {V.DefaultAccountId}, {V.ReceiptCounterAccountId}, {V.IssueCounterAccountId}, {V.GroupCount}, {V.ContentHash}, {V.AdjustmentCounterAccountId}, {V.ObligationAccountId}, {V.VarianceAccountId}) " +
                  $"VALUES (gen_random_uuid(), {version + 1}, now(), '{Admin.Id}', 'direct', '{KcAcc.Id}', '{GoodsAcc.Id}', '{CogsAcc.Id}', 0, repeat('b', 64), '{AdjAcc.Id}', '{OblAcc.Id}', '{VarAcc.Id}')");
        await htx.CommitAsync();
        var e = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => posting);
        Assert.Equal("accounting_configuration_changed", e.Message);
        var after = await Snapshot();
        Assert.Equal(before with { Audit = after.Audit }, after);                                              // the configuration save audited itself; the posting left nothing
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{StockPostingService.KeyOf(doc.Id)}'"));
    }

    [PostgresFact]
    public async Task A_foreign_currency_override_account_is_refused_before_anything_is_written()
    {
        await PrepareOverride();
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {AccT.Table} ({AccT.Id}, {AccT.Code}, {AccT.NameEn}, {AccT.Type}, {AccT.Nature}, {AccT.Statement}, {AccT.IsGroup}, {AccT.IsActive}, {AccT.CurrencyPolicy}, {AccT.CurrencyCode}, {AccT.Revision}, {AccT.CreatedAtUtc}, {AccT.UpdatedAtUtc}) " +
                  $"VALUES ('{id}', '1403', 'jpy only', 1, 1, 1, false, true, 3, 'JPY', 1, now(), now())");
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 4)));
        var before = await Snapshot();
        Assert.Equal(IssueClearingRefusals.IssueCounterOverrideInvalid, await Refusal(doc, new IssueCounterOverride(id, "r")));
        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task A_closed_period_is_refused_with_an_override_exactly_as_without_and_writes_nothing()
    {
        await PrepareOverride();
        var doc = await Approved(Issue(W1, "2026-04-05", L(Fifo, Pcs, 2)));
        var p = (await Calendar.ListAsync(Company.Id)).Single().Periods.Single(x => x.StartDate == new DateOnly(2026, 4, 1));
        Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, p.Id, p.Revision));
        var before = await Snapshot();
        Assert.Equal("fiscal_period_soft_closed", await Refusal(doc, new IssueCounterOverride(KcAcc.Id, "r")));
        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task A_override_account_that_requires_a_cost_center_gets_a_draft_journal_that_the_ordinary_submit_refuses()
    {
        await PrepareOverride();
        var policy = new CostCenterPolicyService(Resolver, Tx, Clock);
        Ok(await policy.SetAccountRuleAsync(Admin.Id, Company.Id, KcAcc.Id, 0, new AccountCostCenterRuleInput(true)));
        var v = await PostIssue(await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 4))), new IssueCounterOverride(KcAcc.Id, "r"));
        var j = (await Journal.GetAsync(Company.Id, v.JournalEntryId!.Value))!;
        Assert.Equal(JournalStatus.Draft, j.Header.Status);                                                    // a draft needs no cost center (the existing rule) ...
        var refused = await Journal.SubmitAsync(Admin.Id, Company.Id, j.Header.Id, j.Header.Revision);
        Assert.Equal((ConfigStatus.Conflict, "cost_center_required"), (refused.Status, refused.Code));        // ... but the dimension rule still applies at submit: no bypass through the override
    }

    private async Task<AccountView> SecondInventoryAccountWithAvgGroupMapped()
    {
        var inv2 = Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("1302", null, "مخزون 2", "Inventory 2", "asset", null, false, null, null)));
        var avgGroup = (await Inv.ListGroupsAsync(Company.Id)).Single(x => x.Code == "AVGG");
        var version = (await Acc.GetAsync(Company.Id, null)).Version!.VersionNo;
        Ok(await Acc.SaveAsync(Admin.Id, Company.Id, version, new InventoryAccountingInput(StockAcc.Id, GoodsAcc.Id, CogsAcc.Id, [new InventoryAccountingGroupInput(avgGroup.Id, inv2.Id)], null, AdjAcc.Id, OblAcc.Id, VarAcc.Id)));
        return inv2;
    }

    [PostgresFact]
    public async Task An_inventory_account_of_another_group_of_the_version_is_refused_as_the_override()
    {
        await PrepareOverride();
        var inv2 = await SecondInventoryAccountWithAvgGroupMapped();                                           // the Fifo document resolves to the default account; Inv2 belongs to the Avg group only
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 4)));
        var before = await Snapshot();
        Assert.Equal(IssueClearingRefusals.IssueCounterOverrideInvalid, await Refusal(doc, new IssueCounterOverride(inv2.Id, "r")));
        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task The_default_inventory_account_is_refused_as_the_override_of_a_document_that_resolves_through_a_group_mapping()
    {
        await PrepareOverride();
        await SecondInventoryAccountWithAvgGroupMapped();
        await ReceiveDoc(Avg, 5m, 25m, "2026-03-11");                                                          // the Avg document resolves to Inv2; the default account StockAcc is not one of its accounts
        var doc = await Approved(Issue(W1, "2026-03-12", L(Avg, Pcs, 2)));
        var before = await Snapshot();
        Assert.Equal(IssueClearingRefusals.IssueCounterOverrideInvalid, await Refusal(doc, new IssueCounterOverride(StockAcc.Id, "r")));
        Assert.Equal(before, await Snapshot());
        var ok = await PostIssue(doc, new IssueCounterOverride(KcAcc.Id, "r"));                                // a proper KC still posts: Dr KC / Cr Inv2
        Assert.Equal(KcAcc.Id, (await JournalLines(ok))[0].Account);
    }
}
