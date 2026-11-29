using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using SL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocumentLine;
using SE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocumentEvent;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Database.IntegrationTests;

/// <summary>Shared fixtures of the S3-0 classes (Phase 3.13 S3-0): the in-work (ambient-transaction) entries of the stock document life cycle. Disposable cluster only.</summary>
public abstract class StockDocumentInWorkBase : StockPostingTestBase
{
    protected CompanyAuditedTransactions Tx => new(Resolver, Audit, Clock);
    protected const string FailFunction = "CREATE FUNCTION zz_forced_failure() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'forced failure' USING ERRCODE = 'P0001'; END $$;";

    protected async Task<(long Docs, long Lines, long Events, long Numbers, long Audit)> Everything() =>
        (await Sql<long>($"SELECT count(*) FROM {SD.Table}"), await Sql<long>($"SELECT count(*) FROM {SL.Table}"), await Sql<long>($"SELECT count(*) FROM {SE.Table}"),
         await Sql<long>($"SELECT count(*) FROM {NI.Table} WHERE {NI.DocType} LIKE 'stock_%'"), await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} BETWEEN 1140 AND 1146"));

    protected async Task AssertBusinessAuditSound()
    {
        var report = await new AuditVerifier(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), AuditKeys, AuditCheckpoints).VerifyAsync(AuditStream.ForBusiness(Company.Id));
        Assert.True(report.Verdict == AuditVerdict.Verified || report.Findings.All(f => f.Severity == FindingSeverity.Note),
            $"business audit stream: {report.Verdict}: {string.Join(", ", report.Findings.Select(f => $"{f.Code}@{f.Seq}"))}");
        Assert.Equal(await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"), report.Events);
    }

    /// <summary>Runs one in-work step in its own ambient transaction and returns the refusal as a result (status and code).</summary>
    protected async Task<(ConfigStatus Status, string Code)> Refused(Func<CompanyAuditedWork, Task<StockDocumentView>> step)
    {
        var e = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => Tx.ExecuteAsync(Company.Id, step));
        var r = e.To<StockDocumentView>();
        return (r.Status, r.Code!);
    }

    /// <summary>The stored columns the view omits (fiscal year, submitted/decided instants, audit detail text, number issue), with timestamps normalised to "set"/"null" and the document id and the number counter to tokens.</summary>
    protected async Task<string> Columns(Guid id)
    {
        var doc = await Sql<string>($"SELECT concat_ws('|', {SD.FiscalYearId}::text, ({SD.SubmittedAtUtc} IS NOT NULL)::text, ({SD.DecidedAtUtc} IS NOT NULL)::text) FROM {SD.Table} WHERE {SD.Id} = '{id}'");
        var audit = await Sql<string>($"SELECT coalesce(string_agg(regexp_replace(replace(coalesce({Audit_.Detail}, ''), '{id}', '<doc>'), '-[0-9]{{6}}', '-<n>', 'g'), ';' ORDER BY {Audit_.Seq}), '') FROM {Audit_.Table} WHERE {Audit_.SubjectId} = '{id}'");
        var num = await Sql<string>($"SELECT coalesce(string_agg(concat_ws('|', {NI.DocType}, {NI.FiscalYearId}::text), ';'), '') FROM {NI.Table} WHERE {NI.DocumentId} = '{id}'");
        return $"{doc}#{audit}#{num}";
    }

    protected static string Shape(StockDocumentView d) => System.Text.Json.JsonSerializer.Serialize(new
    {
        d.DocType, d.Status, d.Revision, d.BranchId, d.SourceWarehouseId, d.TargetWarehouseId, d.DocumentDate, d.Reference, d.Notes, d.CreatedBy, d.SubmittedBy, d.DecidedBy,
        Lines = d.Lines.Select(l => (l.LineNo, l.ItemId, l.UnitId, l.Quantity, l.Factor, l.BaseQuantity, l.Notes)).ToArray(),
        Events = d.Events.Select(e => (e.Kind, e.FromStatus, e.ToStatus, e.ActorUserId, e.Note)).ToArray(),
    });
}

public class StockDocumentInWorkTests : StockDocumentInWorkBase
{
    [PostgresFact]
    public async Task The_in_work_entries_produce_exactly_the_rows_numbering_audit_and_history_of_the_public_methods()
    {
        await PreparePosting();
        var approver = await Approver();
        var input = Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10), L(Avg, Pcs, 2, "n"));

        // the public path
        var d1 = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        var s1 = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d1.Id, d1.Revision));
        var a1 = Ok(await Docs.ApproveAsync(approver.Id, Company.Id, d1.Id, s1.Revision));
        var publicRows = await Everything();

        // the in-work path, one ambient transaction, same input and actors
        var a2 = await Tx.ExecuteAsync(Company.Id, async work =>
        {
            var d = await Docs.CreateInWorkAsync(work, Admin.Id, input);
            var s = await Docs.SubmitInWorkAsync(work, Admin.Id, d.Id, d.Revision);
            return await Docs.ApproveInWorkAsync(work, approver.Id, d.Id, s.Revision);
        });

        Assert.Equal(Shape(a1), Shape(a2));
        Assert.Equal(await Columns(a1.Id), await Columns(a2.Id));                                                   // the stored rows too: fiscal year, decision/submission instants, audit detail, number issue
        Assert.Equal((2, 3), (a2.Lines.Count, a2.Events.Count));
        Assert.Equal("SR-2026-000001", a1.Number);
        Assert.Equal("SR-2026-000002", a2.Number);                                                                  // the next number of the SAME sequence
        var after = await Everything();
        Assert.Equal((publicRows.Docs * 2, publicRows.Lines * 2, publicRows.Events * 2, publicRows.Numbers * 2, publicRows.Audit * 2), after);
        // the audit events of both documents have the same types in the same order
        string Kinds(Guid id) => string.Join(",", Sql<string>($"SELECT string_agg({Audit_.EventType}::text, ',' ORDER BY {Audit_.Seq}) FROM {Audit_.Table} WHERE {Audit_.SubjectId} = '{id}'").GetAwaiter().GetResult());
        Assert.Equal(Kinds(a1.Id), Kinds(a2.Id));
        await AssertBusinessAuditSound();
        // an approved document stays non-editable and is committed with the caller
        Fails(await Docs.UpdateAsync(Admin.Id, Company.Id, a2.Id, a2.Revision, input), ConfigStatus.Conflict, "invalid_status");
        Assert.Equal(StockDocStatus.Approved, (StockDocStatus)(await Docs.GetAsync(Company.Id, a2.Id))!.Status);
    }

    [PostgresFact]
    public async Task Refusals_inside_the_ambient_work_carry_the_codes_of_the_public_methods_and_leave_nothing()
    {
        await PreparePosting();
        var approver = await Approver();
        var draft = await Draft(Receipt(W1, "2026-03-10"));
        var submitted = (await Submitted(Admin, Receipt(W1, "2026-03-10"))).Doc;
        var april = (await Submitted(Admin, Receipt(W1, "2026-04-05"))).Doc;
        var before = await Everything();
        var p = (await Calendar.ListAsync(Company.Id)).Single().Periods.Single(x => x.StartDate == new DateOnly(2026, 4, 1));
        Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, p.Id, p.Revision));
        var gated = await Everything();

        Assert.Equal((ConfigStatus.Invalid, "validation_failed"), await Refused(w => Docs.CreateInWorkAsync(w, Admin.Id, null)));
        Assert.Equal((ConfigStatus.Invalid, "validation_failed"), await Refused(w => Docs.CreateInWorkAsync(w, Admin.Id, Receipt(W1, "2026-03-10", L(Service)))));      // a service is no stock item
        Assert.Equal((ConfigStatus.Invalid, "validation_failed"), await Refused(w => Docs.CreateInWorkAsync(w, Admin.Id, new StockDocumentInput(1, null, Guid.NewGuid(), "2026-03-10", null, null, [L(Fifo)]))));
        Assert.Equal((ConfigStatus.NotFound, "document_not_found"), await Refused(w => Docs.SubmitInWorkAsync(w, Admin.Id, Guid.NewGuid(), 1)));
        Assert.Equal((ConfigStatus.PreconditionFailed, "revision_conflict"), await Refused(w => Docs.SubmitInWorkAsync(w, Admin.Id, draft.Id, draft.Revision + 4)));
        Assert.Equal((ConfigStatus.Conflict, "invalid_status"), await Refused(w => Docs.SubmitInWorkAsync(w, Admin.Id, submitted.Id, submitted.Revision)));              // already submitted
        Assert.Equal((ConfigStatus.Conflict, "invalid_status"), await Refused(w => Docs.ApproveInWorkAsync(w, approver.Id, draft.Id, draft.Revision)));                   // not submitted
        Assert.Equal((ConfigStatus.PreconditionFailed, "revision_conflict"), await Refused(w => Docs.ApproveInWorkAsync(w, approver.Id, submitted.Id, submitted.Revision + 2)));
        Assert.Equal((ConfigStatus.Conflict, "self_approval_not_allowed"), await Refused(w => Docs.ApproveInWorkAsync(w, Admin.Id, submitted.Id, submitted.Revision)));        // the submitter never approves
        Assert.Equal((ConfigStatus.Conflict, "fiscal_period_soft_closed"), await Refused(w => Docs.ApproveInWorkAsync(w, approver.Id, april.Id, april.Revision)));        // the period gate
        Assert.Equal(gated, await Everything());                                                                    // every refusal rolled its whole ambient transaction back
        Assert.Equal(before.Numbers, gated.Numbers);
        // and nothing was half done: the public approval still issues the FIRST number
        Assert.Equal("SR-2026-000001", Ok(await Docs.ApproveAsync(approver.Id, Company.Id, submitted.Id, submitted.Revision)).Number);
    }

    [PostgresFact]
    public async Task A_refusal_caught_by_the_caller_is_undone_by_the_savepoint_and_the_caller_commits_only_its_own_work()
    {
        await PreparePosting();
        var approver = await Approver();
        var s = (await Submitted(Admin, Receipt(W1, "2026-03-10"))).Doc;
        var before = await Everything();
        const short CallerEvent = 1999;

        await Tx.ExecuteAsync(Company.Id, async work =>
        {
            var d = await Docs.CreateInWorkAsync(work, Admin.Id, Receipt(W1, "2026-03-11"));                       // a successful step stays
            var e = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => Docs.ApproveInWorkAsync(work, Admin.Id, s.Id, s.Revision));   // refused: same submitter
            Assert.Equal("self_approval_not_allowed", e.Message);
            async Task<long> Inside(string sql) { await using var q = new NpgsqlCommand(sql, work.Connection, work.Transaction); return Convert.ToInt64(await q.ExecuteScalarAsync()); }
            Assert.Equal(before.Docs + 1, await Inside($"SELECT count(*) FROM {SD.Table}"));
            await work.AppendAuditAsync(new AuditEventData(CallerEvent, ActorUserId: Admin.Id, Detail: "caller work after a caught refusal"));
            Assert.Equal(1L, await Inside($"SELECT count(*) FROM {SD.Table} WHERE {SD.Id} = '{d.Id}'"));
        });
        var after = await Everything();
        Assert.Equal((before.Docs + 1, before.Lines + 1, before.Events + 1, before.Numbers, before.Audit + 1), after);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {CallerEvent}"));
        Assert.Equal(StockDocStatus.Submitted, (StockDocStatus)(await Docs.GetAsync(Company.Id, s.Id))!.Status);
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_caller_rollback_after_create_submit_approve_and_posting_leaves_no_document_no_number_no_event_no_audit_and_no_stock()
    {
        await PreparePosting();
        var approver = await Approver();
        var before = await Everything();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Tx.ExecuteAsync<object?>(Company.Id, async work =>
        {
            var d = await Docs.CreateInWorkAsync(work, Admin.Id, Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10)));
            var s = await Docs.SubmitInWorkAsync(work, Admin.Id, d.Id, d.Revision);
            var a = await Docs.ApproveInWorkAsync(work, approver.Id, d.Id, s.Revision);
            await Posting.PostInWorkAsync(work, Admin.Id, a.Id, a.Revision, Amounts(100m));
            throw new InvalidOperationException("the caller's own step failed after the posting");               // the later failure of a commercial approval
        }));
        Assert.Equal(before, await Everything());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {SP.Table}"));
        var pos = await Cost.GetPositionAsync(Company.Id, Fifo.Id, W1.Id);
        Assert.True(pos is null || pos.Quantity == 0m);
        // no number was consumed beyond the rolled-back counter
        var next = await Approved(Receipt(W1, "2026-03-10"));
        Assert.Equal("SR-2026-000001", next.Number);
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task One_ambient_transaction_creates_submits_approves_and_posts_a_stock_document_and_commits_it_together()
    {
        await PreparePosting();
        var approver = await Approver();
        StockDocumentView doc = null!;
        var posted = await Tx.ExecuteAsync(Company.Id, async work =>
        {
            var d = await Docs.CreateInWorkAsync(work, Admin.Id, Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10), L(Avg, Pcs, 4)));
            var s = await Docs.SubmitInWorkAsync(work, Admin.Id, d.Id, d.Revision);
            var a = await Docs.ApproveInWorkAsync(work, approver.Id, d.Id, s.Revision);
            Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {SD.Table}"));                                  // invisible before the caller commits
            doc = a;
            return await Posting.PostInWorkAsync(work, Admin.Id, a.Id, a.Revision, Amounts(100m, 40m));
        });
        Assert.False(posted.Replayed);
        Assert.Equal(140m, posted.TotalValue);
        Assert.Equal((10m, 100m, 4m, 40m), ((await Pos(Fifo)).Quantity, (await Pos(Fifo)).Value, (await Pos(Avg)).Quantity, (await Pos(Avg)).Value));
        Assert.Equal((1L, 3L), (await Sql<long>($"SELECT count(*) FROM {SD.Table}"), await Sql<long>($"SELECT count(*) FROM {SE.Table}")));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.True(Ok(await Post(doc, Amounts(100m, 40m))).Replayed);
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_forced_failure_after_the_number_is_issued_leaves_no_number_no_approval_and_no_history_row()
    {
        await PreparePosting();
        var approver = await Approver();
        var s = (await Submitted(Admin, Receipt(W1, "2026-03-10"))).Doc;
        var before = await Everything();
        const short CallerEvent = 1999;
        // the approval's history row (kind 5) fails AFTER the number was issued and the status was set
        await Sql(FailFunction + $" CREATE TRIGGER zz_forced_failure BEFORE INSERT ON {SE.Table} FOR EACH ROW WHEN (NEW.{SE.Kind} = 5) EXECUTE FUNCTION zz_forced_failure();");

        await Tx.ExecuteAsync(Company.Id, async work =>
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => Docs.ApproveInWorkAsync(work, approver.Id, s.Id, s.Revision));
            Assert.Equal("P0001", ex.SqlState);
            async Task<long> Inside(string sql) { await using var q = new NpgsqlCommand(sql, work.Connection, work.Transaction); return Convert.ToInt64(await q.ExecuteScalarAsync()); }
            Assert.Equal(before.Numbers, await Inside($"SELECT count(*) FROM {NI.Table} WHERE {NI.DocType} LIKE 'stock_%'"));
            Assert.Equal(2L, await Inside($"SELECT {SD.Status} FROM {SD.Table} WHERE {SD.Id} = '{s.Id}'"));          // still submitted
            Assert.Equal(before.Events, await Inside($"SELECT count(*) FROM {SE.Table}"));
            Assert.Equal(before.Audit, await Inside($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} BETWEEN 1140 AND 1146"));
            await work.AppendAuditAsync(new AuditEventData(CallerEvent, ActorUserId: Admin.Id, Detail: "caller work after a PostgreSQL error"));
        });
        Assert.Equal(before, await Everything());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {CallerEvent}"));
        await AssertBusinessAuditSound();

        await Sql($"DROP TRIGGER zz_forced_failure ON {SE.Table}; DROP FUNCTION zz_forced_failure();");
        Assert.Equal("SR-2026-000001", Ok(await Docs.ApproveAsync(approver.Id, Company.Id, s.Id, s.Revision)).Number);        // the first number: none was consumed
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_failed_savepoint_rollback_poisons_the_work_so_the_partial_effects_cannot_be_committed()
    {
        await PreparePosting();
        var approver = await Approver();
        var s = (await Submitted(Admin, Receipt(W1, "2026-03-10"))).Doc;
        var before = await Everything();
        await Sql(FailFunction + $" CREATE TRIGGER zz_forced_failure BEFORE INSERT ON {SE.Table} FOR EACH ROW WHEN (NEW.{SE.Kind} = 5) EXECUTE FUNCTION zz_forced_failure();");

        var ex = await Assert.ThrowsAsync<AuditIntegrityException>(() => Tx.ExecuteAsync(Company.Id, async work =>
        {
            work.CleanupProbe = step => step == "rollback" ? Task.FromException(new InvalidOperationException("injected")) : Task.CompletedTask;
            await Assert.ThrowsAsync<PostgresException>(() => Docs.ApproveInWorkAsync(work, approver.Id, s.Id, s.Revision));
            Assert.Equal("audit_state_unknown", work.PoisonCode);                                                   // the caller that swallows the refusal and returns would commit: the commit is refused
        }));
        Assert.Equal("audit_state_unknown", ex.Code);
        Assert.Equal(before, await Everything());
    }

    [PostgresFact]
    public async Task Repeating_a_step_with_the_old_revision_inside_the_same_work_is_refused_and_writes_nothing_twice()
    {
        await PreparePosting();
        var approver = await Approver();
        await Tx.ExecuteAsync(Company.Id, async work =>
        {
            var d = await Docs.CreateInWorkAsync(work, Admin.Id, Receipt(W1, "2026-03-10"));
            var s = await Docs.SubmitInWorkAsync(work, Admin.Id, d.Id, d.Revision);
            var again = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => Docs.SubmitInWorkAsync(work, Admin.Id, d.Id, d.Revision));
            Assert.Equal("revision_conflict", again.Message);
            var a = await Docs.ApproveInWorkAsync(work, approver.Id, d.Id, s.Revision);
            var twice = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => Docs.ApproveInWorkAsync(work, approver.Id, d.Id, s.Revision));
            Assert.Equal("revision_conflict", twice.Message);
            Assert.Equal("SR-2026-000001", a.Number);
        });
        Assert.Equal((1L, 3L, 1L), (await Sql<long>($"SELECT count(*) FROM {SD.Table}"), await Sql<long>($"SELECT count(*) FROM {SE.Table}"), await Sql<long>($"SELECT count(*) FROM {NI.Table} WHERE {NI.DocType} LIKE 'stock_%'")));
    }
}

public class StockDocumentInWorkConcurrencyTests : StockDocumentInWorkBase
{
    [PostgresFact]
    public async Task Twelve_concurrent_ApproveInWork_of_one_submitted_document_produce_exactly_one_approval_one_number_and_one_audit_event()
    {
        await PreparePosting();
        var s = (await Submitted(Admin, Receipt(W1, "2026-03-10"))).Doc;
        var approvers = new List<UserRecord>();
        for (var i = 0; i < 12; i++) approvers.Add(await Approver());
        var before = await Everything();

        var outcomes = await Task.WhenAll(approvers.Select(async a =>
        {
            try { return (View: await Tx.ExecuteAsync(Company.Id, w => Docs.ApproveInWorkAsync(w, a.Id, s.Id, s.Revision)), Error: (StockDocumentService.Abort?)null); }
            catch (StockDocumentService.Abort e) { return (View: null, Error: e); }
        }));
        Assert.Equal(1, outcomes.Count(o => o.View is not null));
        Assert.All(outcomes.Where(o => o.Error is not null), o => Assert.Equal((ConfigStatus.PreconditionFailed, "revision_conflict"), (o.Error!.To<StockDocumentView>().Status, o.Error.To<StockDocumentView>().Code!)));
        var after = await Everything();
        Assert.Equal((before.Docs, before.Lines, before.Events + 1, before.Numbers + 1, before.Audit + 1), after);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SE.Table} WHERE {SE.DocumentId} = '{s.Id}' AND {SE.Kind} = 5"));
        Assert.Equal("SR-2026-000001", (await Docs.GetAsync(Company.Id, s.Id))!.Number);
        await AssertBusinessAuditSound();
    }
}

public class StockInWorkLockOrderTests : StockDocumentInWorkBase
{
    /// <summary>
    /// SCOPE NOTE: every participant here takes the SAME global advisory lock FIRST, so this test serialises by construction: it shows only that the CORRECT order works. It does NOT reproduce the inverted-order hazard and
    /// involves no commercial row lock; that pin (a commercial row lock taken before the advisory lock) belongs to S3c (<c>CommercialApprovalLockOrderTests</c>) and is NOT covered here.
    /// The documented lock order (branch advisory lock, then row locks, then audit last): a caller that takes the advisory lock FIRST and then a row lock of its own, running the in-work entries, against concurrent
    /// public stock posting, public approvals and a concurrent warehouse (branch-structure) change, many iterations: no PostgreSQL deadlock (40P01), every operation completes or is cleanly refused.
    /// </summary>
    [PostgresFact]
    public async Task A_caller_taking_the_advisory_lock_first_then_row_locks_never_deadlocks_against_public_posting_approval_and_a_branch_change()
    {
        await PreparePosting();
        var approver = await Approver();
        const int Rounds = 8;
        var failures = new List<Exception>();
        for (var i = 0; i < Rounds; i++)
        {
            var toSubmit = await Draft(Receipt(W1, "2026-03-10"));
            var toApprove = (await Submitted(Admin, Receipt(W1, "2026-03-10"))).Doc;
            var toPost = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 1)));
            var toApprove2 = (await Submitted(Admin, Receipt(W2, "2026-03-10"))).Doc;
            var round = i;

            async Task Guard(Func<Task> step)
            {
                try { await step(); }
                catch (StockDocumentService.Abort) { }                                                              // a clean refusal
                catch (Exception e) { lock (failures) failures.Add(e); }
            }

            await Task.WhenAll(
                Guard(() => Tx.ExecuteAsync(Company.Id, async work =>
                {
                    await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", work.Connection, work.Transaction))                 // FIRST: the advisory lock
                    {
                        lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1); lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2);
                        await lk.ExecuteNonQueryAsync();
                    }
                    await using (var rl = new NpgsqlCommand($"SELECT 1 FROM {SD.Table} WHERE {SD.Id} = @id FOR UPDATE", work.Connection, work.Transaction))   // THEN a row lock of the caller's own
                    {
                        rl.Parameters.AddWithValue("id", toSubmit.Id);
                        await rl.ExecuteScalarAsync();
                    }
                    var s = await Docs.SubmitInWorkAsync(work, Admin.Id, toSubmit.Id, toSubmit.Revision);
                    var d = await Docs.CreateInWorkAsync(work, Admin.Id, Receipt(W1, "2026-03-10"));
                    var d2 = await Docs.SubmitInWorkAsync(work, Admin.Id, d.Id, d.Revision);
                    return await Docs.ApproveInWorkAsync(work, approver.Id, d.Id, d2.Revision);
                })),
                Guard(() => Tx.ExecuteAsync(Company.Id, w => Docs.ApproveInWorkAsync(w, approver.Id, toApprove.Id, toApprove.Revision))),
                Guard(() => Docs.ApproveAsync(approver.Id, Company.Id, toApprove2.Id, toApprove2.Revision)),
                Guard(() => Posting.PostAsync(Admin.Id, Company.Id, toPost.Id, toPost.Revision, Amounts(10m))),
                Guard(async () => await WhDomain.CreateAsync(Admin.Id, Company.Id, Input("LK" + round, (await Main()).Id))));
        }
        Assert.True(failures.Count == 0, "unexpected failures: " + string.Join(" | ", failures.Select(f => f is PostgresException p ? $"{p.SqlState} {p.MessageText}" : f.GetType().Name + ": " + f.Message)));
        Assert.Equal(0, failures.OfType<PostgresException>().Count(p => p.SqlState == "40P01"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }
}


/// <summary>
/// H-1 of the review of PR 256: the branch advisory lock of an in-work entry is taken OUTSIDE its savepoint. A failure of that statement (lock_timeout 55P03, deadlock 40P01, cancellation) aborts the caller's ambient
/// transaction with no savepoint to roll back to; a caller that catches the error and carries on must NOT be able to commit (PostgreSQL would silently roll back the transaction, losing the caller's audit event
/// while the checkpoint is anchored ahead of the stream). The work is poisoned, the commit refuses, nothing is anchored and the next mutation works.
/// </summary>
public class StockDocumentInWorkLockFailureTests : StockDocumentInWorkBase
{
    private async Task<NpgsqlConnection> HoldBranchLockAsync()
    {
        var holder = await Resolver.OpenAsync(Company.Id);
        var htx = await holder.BeginTransactionAsync();
        await using var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", holder, htx);
        lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1); lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2);
        await lk.ExecuteNonQueryAsync();
        return holder;                                                                                              // the open transaction holds the lock until the connection is disposed
    }

    private async Task AssertLockFailureCannotCommit(Func<CompanyAuditedWork, Task> entry)
    {
        var before = await Sql<long>($"SELECT count(*) FROM {Audit_.Table}");
        var everything = await Everything();
        string? code = null;
        await using (await HoldBranchLockAsync())
        {
            var e = await Assert.ThrowsAsync<AuditIntegrityException>(() => Tx.ExecuteAsync(Company.Id, async work =>
            {
                await work.AppendAuditAsync(new AuditEventData(1999, ActorUserId: Admin.Id, Detail: "caller work before"));
                await using (var t = new NpgsqlCommand("SET LOCAL lock_timeout = '200ms'", work.Connection, work.Transaction)) await t.ExecuteNonQueryAsync();
                var inner = await Assert.ThrowsAsync<PostgresException>(() => entry(work));
                Assert.Equal("55P03", inner.SqlState);
                code = work.PoisonCode;
                // the caller swallows the error and carries on
            }));
            Assert.NotNull(code);
            Assert.NotNull(e.Message);
        }
        Assert.Equal(before, await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"));                              // nothing committed, the caller's event included
        Assert.Equal(everything, await Everything());
        await AssertBusinessAuditSound();                                                                           // and the anchor is not ahead of the stream
    }

    [PostgresFact]
    public async Task A_failed_branch_lock_of_CreateInWork_caught_by_the_caller_poisons_the_work_and_the_commit_refuses()
    {
        await PreparePosting();
        await AssertLockFailureCannotCommit(w => Docs.CreateInWorkAsync(w, Admin.Id, Receipt(W1, "2026-03-10")));
        Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10")));                                // the next mutation is not blocked
    }

    [PostgresFact]
    public async Task A_failed_branch_lock_of_SubmitInWork_caught_by_the_caller_poisons_the_work_and_the_commit_refuses()
    {
        await PreparePosting();
        var d = await Draft(Receipt(W1, "2026-03-10"));
        await AssertLockFailureCannotCommit(w => Docs.SubmitInWorkAsync(w, Admin.Id, d.Id, d.Revision));
        Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
    }

    [PostgresFact]
    public async Task A_failed_branch_lock_of_ApproveInWork_caught_by_the_caller_poisons_the_work_and_the_commit_refuses()
    {
        await PreparePosting();
        var approver = await Approver();
        var s = (await Submitted(Admin, Receipt(W1, "2026-03-10"))).Doc;
        await AssertLockFailureCannotCommit(w => Docs.ApproveInWorkAsync(w, approver.Id, s.Id, s.Revision));
        Assert.Equal("SR-2026-000001", Ok(await Docs.ApproveAsync(approver.Id, Company.Id, s.Id, s.Revision)).Number);
    }

    /// <summary>
    /// M-1 of the delta confirmation of PR 256: the touched-mark read and the SAVEPOINT statement also run outside the savepoint. The probe aborts the ambient transaction with a real failing statement just before each one;
    /// the caller catches the error and tries to commit: the work is poisoned, the commit refuses (no silent rollback of a "successful" commit), nothing is committed or anchored and the next mutation works.
    /// </summary>
    [PostgresFact]
    public Task A_failed_touched_mark_statement_caught_by_the_caller_poisons_the_work_and_the_commit_refuses() => AssertEarlyStatementFailureCannotCommit("touched");

    [PostgresFact]
    public Task A_failed_savepoint_statement_caught_by_the_caller_poisons_the_work_and_the_commit_refuses() => AssertEarlyStatementFailureCannotCommit("savepoint");

    private async Task AssertEarlyStatementFailureCannotCommit(string failAt)
    {
        await PreparePosting();
        var before = await Sql<long>($"SELECT count(*) FROM {Audit_.Table}");
        var everything = await Everything();
        string? code = null;
        var e = await Assert.ThrowsAsync<AuditIntegrityException>(() => Tx.ExecuteAsync(Company.Id, async work =>
        {
            await work.AppendAuditAsync(new AuditEventData(1999, ActorUserId: Admin.Id, Detail: "caller work before"));
            work.CleanupProbe = async step =>
            {
                if (step != failAt) return;
                await using var boom = new NpgsqlCommand("SELECT 1/0", work.Connection, work.Transaction);        // a real statement failure: the transaction is now aborted (25P02 for everything after)
                await boom.ExecuteNonQueryAsync();
            };
            var inner = await Assert.ThrowsAsync<PostgresException>(() => Docs.CreateInWorkAsync(work, Admin.Id, Receipt(W1, "2026-03-10")));
            Assert.Equal("22012", inner.SqlState);
            code = work.PoisonCode;
            work.CleanupProbe = null;
            // the caller swallows the error and carries on
        }));
        Assert.Equal("audit_state_unknown", code);
        Assert.NotNull(e.Message);
        Assert.Equal(before, await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"));                              // nothing committed, the caller's event included
        Assert.Equal(everything, await Everything());
        await AssertBusinessAuditSound();                                                                           // and the anchor is not ahead of the stream
        Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10")));                                // the next mutation is not blocked
    }

    /// <summary>Control: <c>PostInWorkAsync</c> takes its locks INSIDE its savepoint, so the same failure is rolled back to the savepoint, the caller may carry on and commit its own work.</summary>
    [PostgresFact]
    public async Task Control_PostInWork_takes_its_lock_inside_the_savepoint_so_a_caught_lock_failure_leaves_the_caller_able_to_commit()
    {
        await PreparePosting();
        var approved = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 1)));
        var before = await Sql<long>($"SELECT count(*) FROM {Audit_.Table}");
        await using (await HoldBranchLockAsync())
        {
            await Tx.ExecuteAsync(Company.Id, async work =>
            {
                await work.AppendAuditAsync(new AuditEventData(1999, ActorUserId: Admin.Id, Detail: "caller work before"));
                await using (var t = new NpgsqlCommand("SET LOCAL lock_timeout = '200ms'", work.Connection, work.Transaction)) await t.ExecuteNonQueryAsync();
                await Assert.ThrowsAnyAsync<Exception>(() => Posting.PostInWorkAsync(work, Admin.Id, approved.Id, approved.Revision, Amounts(10m)));
                Assert.Null(work.PoisonCode);
            });
        }
        Assert.Equal(before + 1, await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"));                          // only the caller's own event
        await AssertBusinessAuditSound();
    }
}
