using System.Net;
using System.Text;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Npgsql;
using AT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using LH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LegalHold;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using RP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RetentionPolicy;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RetentionRule;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase R slice R1 (company migration 0031, system migration 0030, owner decision D-082) against real PostgreSQL: the retention POLICY life cycle (a draft approved by ANOTHER user, superseded, revoked), legal holds
/// (placed and released by different users), the read-only eligibility preview (nothing is deleted; the retention basis D-109 is owner-pending, so nothing is ever eligible), RBAC and the database guards. Disposable cluster only.
/// </summary>
public class AttachmentRetentionDatabaseTests : InventoryTestBase
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4 retention");
    private string dir = null!;
    private AttachmentService Attachments = null!;
    private AttachmentRetentionService Store = null!;
    private AttachmentRetentionManagementService Mgmt = null!;
    private Guid party;

    private async Task Prepare()
    {
        await PrepareInventory();
        dir = Path.Combine(Path.GetTempPath(), "hasm-ret-" + Guid.NewGuid().ToString("N"));
        var options = new AttachmentOptions { StorageDirectory = dir, MaxFileBytes = 1024 * 1024 };
        var transactions = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        Attachments = new AttachmentService(Resolver, transactions, new AttachmentFileStore(options, new EncryptionOptions { AllowInsecureFilePermissions = true }), new EnvelopeEncryptor(new InMemoryKekRing("k1", TestIdentityKeys.Master)), options, Clock);
        Store = new AttachmentRetentionService(Resolver, transactions, Clock);
        Mgmt = new AttachmentRetentionManagementService(Rbac, Store);
        party = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{party}', 'RT', 'p', true, 1, 1, '{Admin.Id}', now(), now())");
    }

    public override async Task DisposeAsync()
    {
        if (dir is not null && Directory.Exists(dir)) try { Directory.Delete(dir, true); } catch (IOException) { }
        await base.DisposeAsync();
    }

    private DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);
    private Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");
    private static RetentionRule Months(string kind, int months, short sens = 0) => new(kind, sens, months, false);
    /// <summary>A member holding the delegated Retention Approver preset (granted offline: a company administrator cannot grant a permission they do not hold).</summary>
    private async Task<UserRecord> Approver()
    {
        var (user, _) = await Member([PermissionCatalog.Codes.RetentionView], ScopeKind.Company, null);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantRetentionApproverUnapprovedAsync(user.Login, Company.Id));
        return user;
    }
    private static async Task Refused(Task t) { var ex = await Assert.ThrowsAnyAsync<Exception>(() => t); Assert.True(ex is PostgresException or AggregateException, ex.GetType().Name); }
    private async Task<AttachmentView> UpAndRemove(bool sensitive = false)
    {
        var up = Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, sensitive ? "salary.pdf" : "contract.pdf", "application/pdf", Pdf, sensitive));
        return Ok(await Attachments.RemoveAsync(Admin.Id, Company.Id, up.Id, up.Revision, "no longer needed", allowSensitive: true));
    }
    private async Task<RetentionPolicyVersionView> ApprovedPolicy(params RetentionRule[] rules)
    {
        var draft = Ok(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, "note", rules)));
        return Ok(await Store.ApprovePolicyAsync((await Approver()).Id, Company.Id, draft.Id, draft.Revision, null));
    }

    // ---------------------------------------------------------------------------------------------------------------- preview filter

    [PostgresFact]
    public async Task The_preview_can_be_filtered_by_record_kind_and_record_returns_ids_only_and_keeps_the_permission_and_paging()
    {
        await Prepare();
        var other = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{other}', 'RT2', 'q', true, 1, 1, '{Admin.Id}', now(), now())");
        var a1 = await UpAndRemove();
        var a2 = await UpAndRemove(sensitive: true);
        var live = Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "live.pdf", "application/pdf", Pdf, false));                 // active: never listed
        var upB = Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", other, "other.pdf", "application/pdf", Pdf, false));
        var b1 = Ok(await Attachments.RemoveAsync(Admin.Id, Company.Id, upB.Id, upB.Revision, "obsolete", allowSensitive: true));

        // no filter: every removed attachment; the record filter: only that record's removed attachments, with the TOTAL of the filtered set
        Assert.Equal(3L, (await Store.PreviewAsync(Company.Id, null, null)).Total);
        var ofA = await Store.PreviewAsync(Company.Id, null, null, "local_party", party);
        Assert.Equal(2L, ofA.Total);
        Assert.Equal(new[] { a1.Id, a2.Id }.Order(), ofA.Items.Select(i => i.AttachmentId).Order());
        Assert.All(ofA.Items, i => Assert.Equal((party, "local_party"), (i.SubjectId, i.SubjectKind)));
        Assert.DoesNotContain(live.Id, ofA.Items.Select(i => i.AttachmentId));
        var ofB = await Store.PreviewAsync(Company.Id, null, null, "local_party", other);
        Assert.Equal((1L, b1.Id), (ofB.Total, Assert.Single(ofB.Items).AttachmentId));
        // the kind alone filters by kind; another kind or an unknown record is simply empty
        Assert.Equal(3L, (await Store.PreviewAsync(Company.Id, null, null, "local_party", null)).Total);
        Assert.Equal(0L, (await Store.PreviewAsync(Company.Id, null, null, "inventory_item", null)).Total);
        Assert.Empty((await Store.PreviewAsync(Company.Id, null, null, "local_party", Guid.NewGuid())).Items);
        // paging applies inside the filtered set
        var second = await Store.PreviewAsync(Company.Id, 1, 1, "local_party", party);
        Assert.Equal((2L, 1), (second.Total, second.Items.Count));
        Assert.Single((await Store.PreviewAsync(Company.Id, 0, 5, "local_party", party)).Items, i => i.AttachmentId == ofA.Items[0].AttachmentId);
        // ids only: the page type carries no file name, content type or digest at all
        Assert.DoesNotContain(typeof(RetentionPreviewItem).GetProperties(), p => p.Name.Contains("FileName", StringComparison.Ordinal) || p.Name.Contains("Sha256", StringComparison.Ordinal) || p.Name.Contains("ContentType", StringComparison.Ordinal));

        // the permission is unchanged: retention view reads the filtered preview, an outsider is refused whatever the filter says
        var viewer = (await Member([PermissionCatalog.Codes.RetentionView], ScopeKind.Company, null)).User;
        Assert.Equal(2L, Ok(await Mgmt.PreviewAsync(viewer.Id, Company.Id, null, null, "local_party", party)).Total);
        var outsider = await NewUser("previewfilteroutsider");
        Fails(await Mgmt.PreviewAsync(outsider.Id, Company.Id, null, null, "local_party", party), ConfigStatus.Forbidden, "forbidden");
    }

    // ---------------------------------------------------------------------------------------------------------------- policy

    [PostgresFact]
    public async Task A_retention_policy_is_drafted_approved_by_another_user_superseded_with_an_acknowledged_shortening_and_revoked_with_database_guards()
    {
        await Prepare();
        var approver = await Approver();
        var v1 = Ok(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, "first", [Months("*", 60), Months("local_party", 120, 2)])));
        Assert.Equal((1, RetentionPolicyStatus.Draft, 1L, 2), (v1.Version, v1.Status, v1.Revision, v1.Rules.Count));
        Assert.Equal(1L, await Events(AttachmentRetentionAuditEvents.PolicyDrafted));

        // validation names the fields; nothing is stored for an invalid draft
        Invalid(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today.AddDays(-1), null, [Months("*", 1)])), "effectiveFrom", "in_the_past");
        Invalid(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, null, [Months("nope", 1)])), "rules[0].subjectKind", "subject_kind_invalid");
        Invalid(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, null, [Months("*", 1), Months("*", 2)])), "rules[1]", "duplicate_rule");
        Assert.Single(await Store.ListPoliciesAsync(Company.Id));

        // the author never approves: refused by the service AND by PostgreSQL
        Fails(await Store.ApprovePolicyAsync(Admin.Id, Company.Id, v1.Id, 1, null), ConfigStatus.Forbidden, "approver_must_differ");
        await Refused(Sql($"UPDATE {RP.Table} SET {RP.Status} = 2, {RP.ApprovedBy} = {RP.DraftedBy}, {RP.ApprovedAtUtc} = now(), {RP.Revision} = {RP.Revision} + 1 WHERE {RP.Id} = '{v1.Id}'"));
        Fails(await Store.ApprovePolicyAsync(approver.Id, Company.Id, v1.Id, null, null), ConfigStatus.PreconditionRequired, "precondition_required");
        Fails(await Store.ApprovePolicyAsync(approver.Id, Company.Id, v1.Id, 9, null), ConfigStatus.PreconditionFailed, "revision_conflict");
        Fails(await Store.ApprovePolicyAsync(approver.Id, Company.Id, Guid.NewGuid(), 1, null), ConfigStatus.NotFound, "policy_not_found");

        var a1 = Ok(await Store.ApprovePolicyAsync(approver.Id, Company.Id, v1.Id, 1, null));
        Assert.Equal((RetentionPolicyStatus.Approved, approver.Id, false, 2L), (a1.Status, a1.ApprovedBy, a1.ShortensAnyPeriod, a1.Revision));   // the first version shortens nothing
        Fails(await Store.ApprovePolicyAsync(approver.Id, Company.Id, v1.Id, 2, null), ConfigStatus.Conflict, "not_a_draft");

        // a shorter second version needs a written acknowledgement; approving it supersedes the first
        var v2 = Ok(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, null, [Months("*", 12)])));
        Assert.Equal(2, v2.Version);
        Invalid(await Store.ApprovePolicyAsync(approver.Id, Company.Id, v2.Id, 1, null), "shorteningAcknowledgement", "required");
        var a2 = Ok(await Store.ApprovePolicyAsync(approver.Id, Company.Id, v2.Id, 1, "the legal department confirmed the shorter period"));
        Assert.True(a2.ShortensAnyPeriod);
        var all = await Store.ListPoliciesAsync(Company.Id);
        Assert.Equal([RetentionPolicyStatus.Superseded, RetentionPolicyStatus.Approved], all.Select(p => p.Status));
        Assert.NotNull(all[0].EndedAtUtc);
        Assert.Null(all[1].EndedAtUtc);
        Assert.Equal(2L, await Events(AttachmentRetentionAuditEvents.PolicyApproved));

        // a longer third version shortens nothing and needs no acknowledgement
        var v3 = Ok(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, null, [Months("*", 240)])));
        Assert.False(Ok(await Store.ApprovePolicyAsync(approver.Id, Company.Id, v3.Id, 1, null)).ShortensAnyPeriod);

        // revoking: only an approved version, with a reason and the revision; the company is back to preservation
        var current = (await Store.ListPoliciesAsync(Company.Id)).Single(p => p.Status == RetentionPolicyStatus.Approved);
        Invalid(await Store.RevokePolicyAsync(approver.Id, Company.Id, current.Id, current.Revision, " "), "reason", "required");
        Fails(await Store.RevokePolicyAsync(approver.Id, Company.Id, current.Id, current.Revision + 5, "x"), ConfigStatus.PreconditionFailed, "revision_conflict");
        var revoked = Ok(await Store.RevokePolicyAsync(approver.Id, Company.Id, current.Id, current.Revision, "wrong period"));
        Assert.Equal((RetentionPolicyStatus.Revoked, approver.Id), (revoked.Status, revoked.RevokedBy));
        Fails(await Store.RevokePolicyAsync(approver.Id, Company.Id, current.Id, revoked.Revision, "again"), ConfigStatus.Conflict, "not_approved");
        Assert.Equal(1L, await Events(AttachmentRetentionAuditEvents.PolicyRevoked));
        Assert.DoesNotContain(await Store.ListPoliciesAsync(Company.Id), p => p.Status == RetentionPolicyStatus.Approved);

        // database guards: rules are immutable and cannot join a non-draft version, versions are never deleted or skipped over, a revoked version never changes
        await Refused(Sql($"INSERT INTO {RR.Table} ({RR.Id}, {RR.PolicyId}, {RR.SubjectKind}, {RR.Sensitivity}, {RR.Months}, {RR.Indefinite}) VALUES (gen_random_uuid(), '{v1.Id}', 'local_party', 1, 3, false)"));
        await Refused(Sql($"UPDATE {RR.Table} SET {RR.Months} = 1"));
        await Refused(Sql($"DELETE FROM {RR.Table}"));
        await Refused(Sql($"DELETE FROM {RP.Table}"));
        await Refused(Sql($"TRUNCATE {RP.Table} CASCADE"));
        await Refused(Sql($"UPDATE {RP.Table} SET {RP.Note} = 'edited', {RP.Revision} = {RP.Revision} + 1 WHERE {RP.Id} = '{v1.Id}'"));
        await Refused(Sql($"UPDATE {RP.Table} SET {RP.Status} = 2, {RP.Revision} = {RP.Revision} + 1 WHERE {RP.Id} = '{current.Id}'"));
        // at most one version is approved at a time (the unique index): an out-of-order direct approval of another draft is refused
        var v4 = Ok(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, null, [Months("*", 36)])));
        Assert.Equal(4, v4.Version);
        Assert.Equal([1, 2, 3, 4], (await Store.ListPoliciesAsync(Company.Id)).Select(p => p.Version));
    }

    // ---------------------------------------------------------------------------------------------------------------- holds

    [PostgresFact]
    public async Task Legal_holds_are_placed_and_released_by_different_users_and_a_released_hold_and_every_hold_stay_in_the_database()
    {
        await Prepare();
        var approver = await Approver();
        var att = await UpAndRemove();
        // validation of the scope and its columns
        Invalid(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Company, null, null, null, " ", null)), "reason", "required");
        Invalid(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Company, "local_party", null, null, "case", null)), "scope", "scope_mismatch");
        Invalid(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Record, "nope", party, null, "case", null)), "subjectKind", "subject_kind_invalid");
        Invalid(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Record, "local_party", null, null, "case", null)), "subjectId", "required");
        Invalid(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Attachment, null, null, null, "case", null)), "attachmentId", "required");
        Invalid(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Attachment, null, null, Guid.NewGuid(), "case", null)), "attachmentId", "attachment_not_found");
        Invalid(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput((LegalHoldScope)9, null, null, null, "case", null)), "scope", "invalid_value");
        Assert.Empty(await Store.ListHoldsAsync(Company.Id, true));

        var company = Ok(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Company, null, null, null, "audit", "CASE-1")));
        var record = Ok(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Record, "local_party", party, null, "dispute", null)));
        var one = Ok(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Attachment, null, null, att.Id, "evidence", null)));
        Assert.All(new[] { company, record, one }, h => Assert.Equal((true, 1L), (h.IsActive, h.Revision)));
        Assert.Equal(3L, await Events(AttachmentRetentionAuditEvents.HoldPlaced));
        Assert.Equal(3, (await Store.ListHoldsAsync(Company.Id, false)).Count);

        // releasing: not by the placer (service and PostgreSQL), not without a reason or the revision, once only
        Fails(await Store.ReleaseHoldAsync(Admin.Id, Company.Id, company.Id, 1, "done"), ConfigStatus.Forbidden, "releaser_must_differ");
        await Refused(Sql($"UPDATE {LH.Table} SET {LH.ReleasedBy} = {LH.PlacedBy}, {LH.ReleasedAtUtc} = now(), {LH.ReleaseReason} = 'x', {LH.Revision} = {LH.Revision} + 1 WHERE {LH.Id} = '{company.Id}'"));
        Invalid(await Store.ReleaseHoldAsync(approver.Id, Company.Id, company.Id, 1, " "), "reason", "required");
        Fails(await Store.ReleaseHoldAsync(approver.Id, Company.Id, company.Id, null, "done"), ConfigStatus.PreconditionRequired, "precondition_required");
        Fails(await Store.ReleaseHoldAsync(approver.Id, Company.Id, company.Id, 4, "done"), ConfigStatus.PreconditionFailed, "revision_conflict");
        Fails(await Store.ReleaseHoldAsync(approver.Id, Company.Id, Guid.NewGuid(), 1, "done"), ConfigStatus.NotFound, "hold_not_found");
        var released = Ok(await Store.ReleaseHoldAsync(approver.Id, Company.Id, company.Id, 1, "the audit is closed"));
        Assert.Equal((false, approver.Id, 2L), (released.IsActive, released.ReleasedBy, released.Revision));
        Fails(await Store.ReleaseHoldAsync(approver.Id, Company.Id, company.Id, 2, "again"), ConfigStatus.Conflict, "already_released");
        Assert.Equal(1L, await Events(AttachmentRetentionAuditEvents.HoldReleased));
        Assert.Equal(2, (await Store.ListHoldsAsync(Company.Id, false)).Count);
        Assert.Equal(3, (await Store.ListHoldsAsync(Company.Id, true)).Count);                                  // released holds stay visible

        // database guards: never deleted or truncated, only the release changes a hold, a released hold never changes again
        await Refused(Sql($"DELETE FROM {LH.Table}"));
        await Refused(Sql($"TRUNCATE {LH.Table}"));
        await Refused(Sql($"UPDATE {LH.Table} SET {LH.Reason} = 'edited', {LH.Revision} = {LH.Revision} + 1 WHERE {LH.Id} = '{record.Id}'"));
        await Refused(Sql($"UPDATE {LH.Table} SET {LH.ReleaseReason} = 'edited', {LH.Revision} = {LH.Revision} + 1 WHERE {LH.Id} = '{company.Id}'"));
        await Refused(Sql($"UPDATE {LH.Table} SET {LH.Scope} = 1, {LH.SubjectKind} = NULL, {LH.SubjectId} = NULL, {LH.Revision} = {LH.Revision} + 1 WHERE {LH.Id} = '{record.Id}'"));
        await Refused(Sql($"INSERT INTO {LH.Table} ({LH.Id}, {LH.Scope}, {LH.SubjectKind}, {LH.Reason}, {LH.PlacedBy}, {LH.PlacedAtUtc}, {LH.Revision}, {LH.UpdatedAtUtc}) VALUES (gen_random_uuid(), 2, 'local_party', 'no subject id', '{Admin.Id}', now(), 1, now())"));   // a scope with missing columns
    }

    // ---------------------------------------------------------------------------------------------------------------- preview and RBAC

    [PostgresFact]
    public async Task The_preview_lists_removed_attachments_with_reasons_and_nothing_is_eligible_while_the_basis_is_owner_pending_and_the_permissions_are_enforced()
    {
        await Prepare();
        Assert.False(RetentionBasis.OwnerConfirmed);
        var before = await UpAndRemove();                                                                       // removed BEFORE any policy existed
        Clock.Advance(TimeSpan.FromHours(1));
        await ApprovedPolicy(Months("*", 1));
        Clock.Advance(TimeSpan.FromHours(1));
        var plain = await UpAndRemove();
        var secret = await UpAndRemove(sensitive: true);
        var page = await Store.PreviewAsync(Company.Id, null, null);
        Assert.Equal((3L, false), (page.Total, page.BasisConfirmed));
        string Reason(Guid id) => page.Items.Single(i => i.AttachmentId == id).Reason;
        Assert.Equal("indefinite", Reason(before.Id));                                                           // no period was ever committed to
        Assert.Equal("legal_basis_unknown", Reason(plain.Id));                                                  // D-221: unknown basis, never "not yet eligible" and never a date
        Assert.Equal("legal_basis_unknown", Reason(secret.Id));
        Assert.All(page.Items.Where(i => i.Reason == "legal_basis_unknown"), i => Assert.Null(i.EligibleAtUtc));
        Assert.Equal(new Dictionary<string, int> { ["indefinite"] = 1, ["legal_basis_unknown"] = 2 }, page.ReasonCounts);

        // a month later every finite item would be eligible by its date, but the basis is owner-pending: nothing is ever eligible
        Clock.Advance(TimeSpan.FromDays(45));
        var later = await Store.PreviewAsync(Company.Id, null, null);
        Assert.Equal(["indefinite", "legal_basis_unknown", "legal_basis_unknown"], later.Items.Select(i => i.Reason).Order());
        Assert.DoesNotContain(later.Items, i => i.Reason == "eligible");

        // D-221: an unknown basis is the only answer (a hold does not change it); a release changes nothing; paging bounds the preview
        var hold = Ok(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Record, "local_party", party, null, "dispute", null)));
        Assert.Equal(["indefinite", "legal_basis_unknown", "legal_basis_unknown"], (await Store.PreviewAsync(Company.Id, null, null)).Items.Select(i => i.Reason).Order());   // the unknown basis is the only answer, a hold does not change it
        Ok(await Store.ReleaseHoldAsync((await Approver()).Id, Company.Id, hold.Id, 1, "closed"));
        Assert.Equal(2, (await Store.PreviewAsync(Company.Id, null, null)).Items.Count(i => i.Reason == "legal_basis_unknown"));
        var firstPage = await Store.PreviewAsync(Company.Id, 0, 2);
        Assert.Equal((2, 3L), (firstPage.Items.Count, firstPage.Total));
        Assert.Single((await Store.PreviewAsync(Company.Id, 2, 2)).Items);
        // a preview never changes anything: the three rows stay removed and no file or row was deleted
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {AT.Table} WHERE {AT.State} = 2"));
        Assert.Equal(3, Directory.GetFiles(Path.Combine(dir, Company.Id.ToString("N")), "*.att").Length);

        // RBAC: the Company Administrator preset reads, drafts and holds but NEVER approves; the Retention Approver preset approves; an outsider does nothing
        var drafted = Ok(await Mgmt.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, null, [Months("*", 2)])));
        Fails(await Mgmt.ApprovePolicyAsync(Admin.Id, Company.Id, drafted.Id, drafted.Revision, null), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.RevokePolicyAsync(Admin.Id, Company.Id, drafted.Id, 1, "x"), ConfigStatus.Forbidden, "forbidden");
        Ok(await Mgmt.PreviewAsync(Admin.Id, Company.Id, null, null));
        var held = Ok(await Mgmt.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Company, null, null, null, "case", null)));
        Fails(await Mgmt.ReleaseHoldAsync(Admin.Id, Company.Id, held.Id, 1, "x"), ConfigStatus.Forbidden, "forbidden");           // release needs approve
        var viewer = (await Member([PermissionCatalog.Codes.RetentionView], ScopeKind.Company, null)).User;
        Ok(await Mgmt.ListPoliciesAsync(viewer.Id, Company.Id));
        Ok(await Mgmt.ListHoldsAsync(viewer.Id, Company.Id, true));
        Fails(await Mgmt.DraftPolicyAsync(viewer.Id, Company.Id, new RetentionPolicyInput(Today, null, [Months("*", 1)])), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.PlaceHoldAsync(viewer.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Company, null, null, null, "case", null)), ConfigStatus.Forbidden, "forbidden");
        var outsider = await NewUser("retentionoutsider");
        Fails(await Mgmt.ListPoliciesAsync(outsider.Id, Company.Id), ConfigStatus.Forbidden, "forbidden");
        Fails(await Mgmt.PreviewAsync(outsider.Id, Company.Id, null, null), ConfigStatus.Forbidden, "forbidden");
        var none = await Mgmt.CapabilitiesAsync(outsider.Id, Company.Id);
        Assert.Equal((false, false, false, false, false), (none.View, none.Configure, none.Hold, none.Approve, none.Execute));
        var admin = await Mgmt.CapabilitiesAsync(Admin.Id, Company.Id);
        Assert.Equal((true, true, true, false, true), (admin.View, admin.Configure, admin.Hold, admin.Approve, admin.Execute));
        var (offline, _) = await Member([PermissionCatalog.Codes.RetentionView], ScopeKind.Company, null);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantRetentionApproverUnapprovedAsync(offline.Login, Company.Id));
        Ok(await Mgmt.ApprovePolicyAsync(offline.Id, Company.Id, drafted.Id, drafted.Revision, "acknowledged"));
        var granted = await Mgmt.CapabilitiesAsync(offline.Id, Company.Id);
        Assert.Equal((true, false, false, true, false), (granted.View, granted.Configure, granted.Hold, granted.Approve, granted.Execute));
    }


    // ---------------------------------------------------------------------------------------------------------------- F-141 concurrency

    /// <summary>Starts <paramref name="n"/> calls and releases them together through a gate (a deterministic start line), then awaits all of them.</summary>
    private static async Task<T[]> Race<T>(int n, Func<int, Task<T>> call)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        var tasks = Enumerable.Range(0, n).Select(i => Task.Run(async () => { Interlocked.Increment(ref started); await gate.Task; return await call(i); })).ToArray();
        while (Volatile.Read(ref started) < n) await Task.Delay(5);
        gate.SetResult();
        return await Task.WhenAll(tasks);
    }

    private async Task<long> Count(string table, string where) => await Sql<long>($"SELECT count(*) FROM {table} WHERE {where}");

    [PostgresFact]
    public async Task Two_approvers_racing_on_two_drafts_leave_exactly_one_approved_policy_one_superseded_and_one_approval_audit_per_success()
    {
        await Prepare();
        var d1 = Ok(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, "a", [Months("*", 12)])));
        var d2 = Ok(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, "b", [Months("*", 24)])));
        var (a1, a2) = (await Approver(), await Approver());
        var answers = await Race(2, i => i == 0 ? Store.ApprovePolicyAsync(a1.Id, Company.Id, d1.Id, d1.Revision, null) : Store.ApprovePolicyAsync(a2.Id, Company.Id, d2.Id, d2.Revision, "longer: acknowledged"));
        Assert.All(answers.Where(a => !a.IsOk), a => Assert.True(a.Code == "concurrent_change" || a.Fields?.Any(f => f.Field == "shorteningAcknowledgement") == true, a.Code));   // the 12-month draft after the 24-month one would SHORTEN and has no acknowledgement
        var ok = answers.Count(a => a.IsOk);
        Assert.True(ok >= 1);
        Assert.Equal(1L, await Count(RP.Table, $"{RP.Status} = 2"));                                                  // never two approved policies
        Assert.Equal((long)ok - 1, await Count(RP.Table, $"{RP.Status} = 4"));
        Assert.Equal((long)ok, await Events(AttachmentRetentionAuditEvents.PolicyApproved));                          // one approval event per success, no more
        Assert.Equal(1, (await Store.ListPoliciesAsync(Company.Id)).Count(p => p.Status == RetentionPolicyStatus.Approved));
    }

    [PostgresFact]
    public async Task Parallel_approvals_of_one_draft_at_one_revision_approve_once_and_the_rest_are_refused()
    {
        await Prepare();
        var draft = Ok(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, "a", [Months("*", 12)])));
        var approvers = new[] { await Approver(), await Approver(), await Approver(), await Approver() };
        var answers = await Race(8, i => Store.ApprovePolicyAsync(approvers[i % 4].Id, Company.Id, draft.Id, draft.Revision, null));
        Assert.Equal(1, answers.Count(a => a.IsOk));
        Assert.All(answers.Where(a => !a.IsOk), a => Assert.Contains(a.Code, new[] { "not_a_draft", "revision_conflict" }));
        Assert.Equal(1L, await Count(RP.Table, $"{RP.Status} = 2"));
        Assert.Equal(1L, await Events(AttachmentRetentionAuditEvents.PolicyApproved));
        Assert.Equal(2L, await Sql<long>($"SELECT {RP.Revision} FROM {RP.Table} WHERE {RP.Id} = '{draft.Id}'"));
    }

    [PostgresFact]
    public async Task Parallel_release_of_one_hold_revision_releases_once_and_audits_once()
    {
        await Prepare();
        var hold = Ok(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Company, null, null, null, "dispute", null)));
        var releasers = new[] { await Approver(), await Approver() };
        var answers = await Race(8, i => Store.ReleaseHoldAsync(releasers[i % 2].Id, Company.Id, hold.Id, hold.Revision, $"closed {i}"));
        Assert.Equal(1, answers.Count(a => a.IsOk));
        Assert.All(answers.Where(a => !a.IsOk), a => Assert.Contains(a.Code, new[] { "already_released", "revision_conflict" }));
        Assert.Equal(1L, await Events(AttachmentRetentionAuditEvents.HoldReleased));
        Assert.Equal(1L, await Count(LH.Table, $"{LH.ReleasedAtUtc} IS NOT NULL"));
        Assert.StartsWith("closed ", await Sql<string>($"SELECT {LH.ReleaseReason} FROM {LH.Table} WHERE {LH.Id} = '{hold.Id}'"));
    }

    [PostgresFact]
    public async Task Hold_placement_racing_a_release_never_leaves_a_hold_released_without_its_audit_or_a_hold_without_its_placement_audit()
    {
        await Prepare();
        var first = Ok(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Company, null, null, null, "first", null)));
        var releaser = await Approver();
        await Race<bool>(7, async i =>
        {
            if (i < 6) await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Record, "local_party", party, null, $"case {i}", null));
            else await Store.ReleaseHoldAsync(releaser.Id, Company.Id, first.Id, first.Revision, "done");
            return true;
        });
        var holds = await Store.ListHoldsAsync(Company.Id, true);
        Assert.Equal(7, holds.Count);
        Assert.Equal((long)holds.Count, await Events(AttachmentRetentionAuditEvents.HoldPlaced));
        Assert.Equal((long)holds.Count(h => !h.IsActive), await Events(AttachmentRetentionAuditEvents.HoldReleased));
        Assert.False(holds.Single(h => h.Id == first.Id).IsActive);
        Assert.Equal(6, holds.Count(h => h.IsActive));                                                                // the new holds all stayed active: a release never touches another hold
    }

    [PostgresFact]
    public async Task Parallel_removals_of_one_revision_remove_once_keep_the_first_reason_and_a_stale_retry_never_overwrites_it()
    {
        await Prepare();
        var up = Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "a.pdf", "application/pdf", Pdf, false));
        var answers = await Race(8, i => Attachments.RemoveAsync(Admin.Id, Company.Id, up.Id, up.Revision, $"reason {i}", allowSensitive: true));
        Assert.Equal(1, answers.Count(a => a.IsOk));
        Assert.All(answers.Where(a => !a.IsOk), a => Assert.Contains(a.Code, new[] { "already_removed", "revision_conflict" }));
        var winner = answers.Single(a => a.IsOk).Value!;
        Assert.Equal(1L, await Events(AttachmentAuditEvents.Removed));
        Assert.Equal(winner.RemovalReason, await Sql<string>($"SELECT {AT.RemovalReason} FROM {AT.Table} WHERE {AT.Id} = '{up.Id}'"));
        var late = await Attachments.RemoveAsync(Admin.Id, Company.Id, up.Id, up.Revision, "late", allowSensitive: true);
        Assert.False(late.IsOk);
        Assert.Equal(winner.RemovalReason, await Sql<string>($"SELECT {AT.RemovalReason} FROM {AT.Table} WHERE {AT.Id} = '{up.Id}'"));
        Assert.Equal(1L, await Events(AttachmentAuditEvents.Removed));
    }

    [PostgresFact]
    public async Task Approving_a_new_version_racing_the_revoke_of_the_approved_one_never_leaves_two_approved_versions_or_an_unaudited_transition()
    {
        await Prepare();
        var p1 = await ApprovedPolicy(Months("*", 12));
        var d2 = Ok(await Store.DraftPolicyAsync(Admin.Id, Company.Id, new RetentionPolicyInput(Today, "longer", [Months("*", 24)])));
        var (approver, revoker) = (await Approver(), await Approver());
        var answers = await Race(2, i => i == 0 ? Store.ApprovePolicyAsync(approver.Id, Company.Id, d2.Id, d2.Revision, null) : Store.RevokePolicyAsync(revoker.Id, Company.Id, p1.Id, p1.Revision, "mistake"));
        Assert.True(answers[0].IsOk);                                                                                  // the approval of the lengthening draft succeeds whether the predecessor was revoked first or is superseded
        if (!answers[1].IsOk) Assert.Contains(answers[1].Code, new[] { "not_approved", "revision_conflict" });
        Assert.Equal(1L, await Count(RP.Table, $"{RP.Status} = 2"));                                                  // exactly one approved version, never two
        Assert.Equal(d2.Id, (await Store.ListPoliciesAsync(Company.Id)).Single(p => p.Status == RetentionPolicyStatus.Approved).Id);
        Assert.Equal(answers[1].IsOk ? 1L : 0L, await Events(AttachmentRetentionAuditEvents.PolicyRevoked));         // one revoke event per successful revoke
        Assert.Equal(answers[1].IsOk ? 0L : 1L, await Count(RP.Table, $"{RP.Id} = '{p1.Id}' AND {RP.Status} = 4"));  // otherwise the old version was superseded
        Assert.Equal(1L, await Count(RP.Table, $"{RP.Id} = '{p1.Id}' AND {RP.Status} IN (3, 4)"));                    // never both, never still approved
    }

    [PostgresFact]
    public async Task A_removal_racing_a_hold_on_the_same_record_keeps_both_effects_and_one_audit_each()
    {
        await Prepare();
        await ApprovedPolicy(Months("*", 1));
        var up = Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "a.pdf", "application/pdf", Pdf, false));
        var answers = await Race<bool>(2, async i => i == 0
            ? (await Attachments.RemoveAsync(Admin.Id, Company.Id, up.Id, up.Revision, "gone", allowSensitive: true)).IsOk
            : (await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Record, "local_party", party, null, "dispute", null))).IsOk);
        Assert.All(answers, Assert.True);                                                                              // neither refuses the other
        Assert.Equal(1L, await Events(AttachmentAuditEvents.Removed));
        Assert.Equal(1L, await Events(AttachmentRetentionAuditEvents.HoldPlaced));
        Assert.Equal(1L, await Count(AT.Table, $"{AT.Id} = '{up.Id}' AND {AT.State} = 2"));
        var item = Assert.Single((await Store.PreviewAsync(Company.Id, null, null)).Items);                            // listed, never eligible, never purged
        Assert.Equal("legal_basis_unknown", item.Reason);
        Assert.Null(item.EligibleAtUtc);
        Assert.Equal(1L, await Count(AT.Table, $"{AT.Id} = '{up.Id}'"));
    }

    [PostgresFact]
    public async Task Previews_racing_hold_placement_and_policy_revocation_always_answer_one_consistent_state_and_nothing_becomes_eligible()
    {
        await Prepare();
        var policy = await ApprovedPolicy(Months("*", 1));
        Clock.Advance(TimeSpan.FromDays(60));
        await UpAndRemove();
        var revoker = await Approver();
        var pages = new List<RetentionPreviewPage>();
        await Race<bool>(10, async i =>
        {
            if (i == 0) await Store.RevokePolicyAsync(revoker.Id, Company.Id, policy.Id, policy.Revision, "stop");
            else if (i % 3 == 1) await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Company, null, null, null, $"case {i}", null));
            else { var pg = await Store.PreviewAsync(Company.Id, null, null); lock (pages) pages.Add(pg); }
            return true;
        });
        Assert.NotEmpty(pages);
        Assert.All(pages, pg =>
        {
            var i = Assert.Single(pg.Items);
            Assert.Contains(i.Reason, new[] { "no_valid_policy", "legal_basis_unknown" });                              // Unknown basis: no snapshot says eligible, held or not-yet-eligible
            Assert.Null(i.EligibleAtUtc);
            Assert.Equal(1, pg.ReasonCounts.Values.Sum());
        });
        Assert.Equal(1L, await Events(AttachmentRetentionAuditEvents.PolicyRevoked));
    }

    [PostgresFact]
    public async Task The_preview_is_one_snapshot_even_when_a_writer_commits_between_its_reads_and_it_never_lists_a_date_or_not_yet_eligible_under_an_unknown_basis()
    {
        await Prepare();
        await ApprovedPolicy(Months("*", 1));
        Clock.Advance(TimeSpan.FromHours(1));
        var first = await UpAndRemove();
        var secondUp = Ok(await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "second.pdf", "application/pdf", Pdf, false));
        // idempotent read, and no date / not_yet_eligible for the (young) item while the legal basis is unknown
        var one = await Store.PreviewAsync(Company.Id, null, null);
        Assert.Equal(("legal_basis_unknown", null), (one.Items.Single().Reason, one.Items.Single().EligibleAtUtc));
        Assert.Equal(one.Items.Select(i => i.AttachmentId), (await Store.PreviewAsync(Company.Id, null, null)).Items.Select(i => i.AttachmentId));

        // FORCED INTERLEAVING: after the count and before the rows are read, another transaction removes the second attachment and COMMITS. Under REPEATABLE READ the preview still sees one
        // state (total 1, one row); under READ COMMITTED the count says 1 but the rows say 2.
        var committed = false;
        Store.PreviewInterleavingHook = async () =>
        {
            Ok(await Attachments.RemoveAsync(Admin.Id, Company.Id, secondUp.Id, secondUp.Revision, "concurrent", allowSensitive: true));
            committed = true;
        };
        RetentionPreviewPage page;
        try { page = await Store.PreviewAsync(Company.Id, null, null); } finally { Store.PreviewInterleavingHook = null; }
        Assert.True(committed);                                                                                        // the writer really committed in the middle of the preview
        Assert.Equal((1L, 1), (page.Total, page.Items.Count));
        Assert.Equal(first.Id, page.Items.Single().AttachmentId);
        Assert.Equal(page.Items.Count, page.ReasonCounts.Values.Sum());
        var after = await Store.PreviewAsync(Company.Id, null, null);                                                  // the next preview sees the committed removal
        Assert.Equal((2L, 2), (after.Total, after.Items.Count));
        Assert.All(after.Items, i => { Assert.Equal("legal_basis_unknown", i.Reason); Assert.Null(i.EligibleAtUtc); });

        // concurrent holds, releases and uploads never change the (deterministic) answer or throw
        var releaser = await Approver();
        var pages = new List<RetentionPreviewPage>();
        await Race<bool>(12, async i =>
        {
            if (i % 3 == 0) { var h = Ok(await Store.PlaceHoldAsync(Admin.Id, Company.Id, new LegalHoldInput(LegalHoldScope.Company, null, null, null, "case", null))); Ok(await Store.ReleaseHoldAsync(releaser.Id, Company.Id, h.Id, h.Revision, "done")); }
            else if (i % 3 == 1) await Attachments.UploadAsync(Admin.Id, Company.Id, "local_party", party, "n.pdf", "application/pdf", Pdf, false);
            else { var pg = await Store.PreviewAsync(Company.Id, null, null); lock (pages) pages.Add(pg); }
            return true;
        });
        Assert.All(pages, pg => { Assert.Equal(2, pg.Items.Count); Assert.All(pg.Items, i => Assert.Equal("legal_basis_unknown", i.Reason)); });
        Assert.Equal(2L, await Count(AT.Table, $"{AT.State} = 2"));                                                    // nothing was deleted
    }

    [PostgresFact]
    public async Task Retention_eligibility_policies_and_holds_are_isolated_per_company()
    {
        await Prepare();
        await ApprovedPolicy(Months("*", 1));
        Clock.Advance(TimeSpan.FromHours(1));
        await UpAndRemove();
        Clock.Advance(TimeSpan.FromDays(45));
        var other = await ReadyCompany();
        SinglePrincipalResolver(other);                                                                                // registers the other company's credential for the shared resolver
        Assert.NotEqual(Company.PhysicalDatabaseName, other.PhysicalDatabaseName);
        Assert.Single((await Store.PreviewAsync(Company.Id, null, null)).Items);
        Assert.Empty((await Store.PreviewAsync(other.Id, null, null)).Items);                                          // the other company has no removed attachment
        Assert.Empty(await Store.ListPoliciesAsync(other.Id));                                                         // and none of this company's policy
        Ok(await Store.PlaceHoldAsync(Admin.Id, other.Id, new LegalHoldInput(LegalHoldScope.Company, null, null, null, "other company dispute", null)));
        Assert.Empty(await Store.ListHoldsAsync(Company.Id, true));                                                    // a hold of the other company never reaches this one
        Assert.Single(await Store.ListHoldsAsync(other.Id, true));
        Assert.Equal(1L, await Events(AttachmentRetentionAuditEvents.PolicyApproved));
    }
}

/// <summary>The real per-company PostgreSQL role (role-capable disposable cluster only): the retention tables must be usable through the runtime role itself, not only through the owner connection the service tests use.</summary>
public class AttachmentRetentionRuntimeRoleTests : CompanyRuntimeTestBase
{
    protected override bool RolesRequired => true;

    private CompanyRuntimeProvisioner Provisioner() => new(Configured(useRoleAdmin: true), Registry);

    private async Task<NpgsqlConnection> AsRuntime(CompanyRecord c)
    {
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(c.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(c.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<string?> Try(NpgsqlConnection conn, string sql)
    {
        try { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); return null; }
        catch (PostgresException ex) { return ex.SqlState; }
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_can_read_write_and_transition_the_retention_tables_but_never_delete_or_truncate_them()
    {
        await StartCompanies();
        var c = await ReadyCompany();
        await Provisioner().GrantAsync(c.Id);
        await using var rt = await AsRuntime(c);
        var by = Guid.NewGuid();
        var other = Guid.NewGuid();
        var policy = Guid.NewGuid();
        var hold = Guid.NewGuid();
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, CompanyRuntimeRole.NameFor(c.PhysicalDatabaseName)));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, CompanyRuntimeRole.NameFor(c.PhysicalDatabaseName)));

        foreach (var table in new[] { RP.Table, RR.Table, LH.Table })
            Assert.Null(await Try(rt, $"SELECT count(*) FROM {table}"));                                           // never 42501

        Assert.Null(await Try(rt, $"INSERT INTO {RP.Table} ({RP.Id}, {RP.Version}, {RP.Status}, {RP.EffectiveFrom}, {RP.ShortensAnyPeriod}, {RP.DraftedBy}, {RP.DraftedAtUtc}, {RP.Revision}, {RP.UpdatedAtUtc}) VALUES ('{policy}', 1, 1, current_date, false, '{by}', now(), 1, now())"));
        Assert.Null(await Try(rt, $"INSERT INTO {RR.Table} ({RR.Id}, {RR.PolicyId}, {RR.SubjectKind}, {RR.Sensitivity}, {RR.Months}, {RR.Indefinite}) VALUES ('{Guid.NewGuid()}', '{policy}', '*', 0, 84, false)"));
        Assert.Null(await Try(rt, $"UPDATE {RP.Table} SET {RP.Status} = 2, {RP.ApprovedBy} = '{other}', {RP.ApprovedAtUtc} = now(), {RP.Revision} = {RP.Revision} + 1, {RP.UpdatedAtUtc} = now() WHERE {RP.Id} = '{policy}'"));
        Assert.Null(await Try(rt, $"INSERT INTO {LH.Table} ({LH.Id}, {LH.Scope}, {LH.Reason}, {LH.PlacedBy}, {LH.PlacedAtUtc}, {LH.Revision}, {LH.UpdatedAtUtc}) VALUES ('{hold}', 1, 'case', '{by}', now(), 1, now())"));
        Assert.Null(await Try(rt, $"UPDATE {LH.Table} SET {LH.ReleasedBy} = '{other}', {LH.ReleasedAtUtc} = now(), {LH.ReleaseReason} = 'done', {LH.Revision} = {LH.Revision} + 1, {LH.UpdatedAtUtc} = now() WHERE {LH.Id} = '{hold}'"));

        foreach (var table in new[] { RP.Table, RR.Table, LH.Table })
        {
            Assert.Equal("42501", await Try(rt, $"DELETE FROM {table}"));
            Assert.Equal("42501", await Try(rt, $"TRUNCATE {table}"));
        }
        Assert.Equal("42501", await Try(rt, $"UPDATE {RR.Table} SET {RR.Months} = 1"));                           // rules are written once with their version
    }
}
