using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Access;

/// <summary>What a permission allows. Names are persisted as lower-case suffixes of permission codes; never rename.</summary>
public enum PermissionAction { View, Create, Update, Delete, Approve, Post, Export, Print, Activate, Designate, Close, FinalClose, Reopen, Recode, Restructure, Configure, Submit, Reverse, Override, Upload, Apply, Cancel, NegativeException, Hold, Execute, Recreate, Correct, Import, Match, Review, Acknowledge, Design, Publish, Retire, Retry, Allocate, Request, Analyze, Release, Prepare, Accept, Run, Share, Flow, Register, Transition, Skip }

/// <summary>
/// Granularity at which a role assignment applies. Numeric values are persisted; never renumber.
/// Company covers everything in the company; Branch and Warehouse cover only the identified branch/warehouse.
/// </summary>
public enum ScopeKind : short { Company = 0, Branch = 1, Warehouse = 2, CostCenter = 3 }

/// <summary>A concrete target of an authorization check (what the caller wants to act on).</summary>
public readonly record struct ScopeTarget(ScopeKind Kind, Guid? Id)
{
    public static ScopeTarget Company { get; } = new(ScopeKind.Company, null);
    public static ScopeTarget Branch(Guid id) => new(ScopeKind.Branch, id);
    public static ScopeTarget Warehouse(Guid id) => new(ScopeKind.Warehouse, id);
    public static ScopeTarget CostCenter(Guid id) => new(ScopeKind.CostCenter, id);

    /// <summary>A Company target has no id; Branch and Warehouse targets require a non-empty id.</summary>
    public bool IsWellFormed => Kind switch
    {
        ScopeKind.Company => Id is null,
        ScopeKind.Branch or ScopeKind.Warehouse or ScopeKind.CostCenter => Id is { } id && id != Guid.Empty,
        _ => false,
    };
}

/// <summary>A resource whose permissions can be granted. <see cref="Scope"/> is the narrowest scope the resource's data lives at.</summary>
/// <param name="AcceptsCostCenter">The resource also accepts cost-center-scoped grants (journal entries and ledger reports carry cost-center allocations).</param>
public sealed record PermissionResource(string Key, ScopeKind Scope, IReadOnlyList<PermissionAction> Actions, bool AcceptsCostCenter = false);

/// <summary>A structured permission: <c>resource.action</c>, for example <c>access.roles.update</c>.</summary>
public sealed record Permission(PermissionResource Resource, PermissionAction Action)
{
    public string Code => $"{Resource.Key}.{Action.ToString().ToLowerInvariant()}";
    public override string ToString() => Code;
}

/// <summary>
/// The structured permission catalog. The catalog is code: roles reference permissions by code, unknown codes are
/// rejected and never grant anything. Later phases register their resources here (together with a migration that
/// extends the preset roles); this phase registers only the resources of access administration itself.
/// </summary>
public sealed partial class PermissionCatalog
{
    private readonly Dictionary<string, Permission> byCode;

    public IReadOnlyList<PermissionResource> Resources { get; }
    public IReadOnlyCollection<Permission> All => byCode.Values;

    public PermissionCatalog(IEnumerable<PermissionResource> resources)
    {
        Resources = [.. resources];
        byCode = [];
        foreach (var resource in Resources)
        {
            if (!ResourceKey().IsMatch(resource.Key)) throw new ArgumentException("Invalid resource key.", nameof(resources));
            foreach (var action in resource.Actions)
            {
                var permission = new Permission(resource, action);
                if (!byCode.TryAdd(permission.Code, permission)) throw new ArgumentException("Duplicate permission.", nameof(resources));
            }
        }
    }

    [GeneratedRegex(@"^[a-z][a-z0-9]*(\.[a-z][a-z0-9]*){0,2}$")]
    private static partial Regex ResourceKey();

    public bool TryGet(string? code, out Permission permission)
    {
        permission = null!;
        return code is not null && byCode.TryGetValue(code, out permission!);
    }

    /// <summary>Resources of access administration (this phase). All of them are company-wide administrative data.</summary>
    public static PermissionCatalog Default { get; } = new(
    [
        new("access.members", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Delete]),
        new("access.roles", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Delete]),
        new("access.assignments", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Delete]),
        new("access.audit", ScopeKind.Company, [PermissionAction.View]),
        // The company MFA policy (Phase 4.1 S3b-1b, system migration 0034): view it, change it (an MFA-fresh, audited action). Only the Company Administrator preset holds it.
        new("access.mfapolicy", ScopeKind.Company, [PermissionAction.View, PermissionAction.Update]),
        // Company administration (Phase 3.1A-2, system migration 0006).
        new("company.profile", ScopeKind.Company, [PermissionAction.View, PermissionAction.Update]),
        new("company.settings", ScopeKind.Company, [PermissionAction.View, PermissionAction.Update]),
        new("company.currencies", ScopeKind.Company, [PermissionAction.View, PermissionAction.Update]),
        new("company.config", ScopeKind.Company, [PermissionAction.View]),
        // Branch management (Phase 3.1B, system migration 0007). Viewing and editing a branch are exercisable through a branch-scoped assignment
        // (only for that branch); creating, activating/deactivating and designating the main branch change the company structure and are company-wide only.
        new("company.branches", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Update]),
        new("company.branchstructure", ScopeKind.Company, [PermissionAction.Create, PermissionAction.Activate, PermissionAction.Designate]),
        // Warehouse management (Phase 3.1C, system migration 0008). Viewing and editing a warehouse are exercisable through a warehouse-scoped assignment
        // (only for that warehouse; no inheritance from branch scope); creating and activating/deactivating change the company structure: company-wide only.
        new("company.warehouses", ScopeKind.Warehouse, [PermissionAction.View, PermissionAction.Update]),
        new("company.warehousestructure", ScopeKind.Company, [PermissionAction.Create, PermissionAction.Activate]),
        // Fiscal calendar (Phase 3.1D, system migration 0009): company-wide only. Soft closing, reopening a soft close and final closing are separate permissions.
        new("company.fiscalyears", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Close]),
        new("company.fiscalperiods", ScopeKind.Company, [PermissionAction.Close, PermissionAction.FinalClose, PermissionAction.Reopen]),
        // Exceptional reopening of a Final Closed period or a closed year is an APPROVAL workflow: Create = request it, Approve = approve (and execute) it.
        // Approve is in no preset except Fiscal Approver, and never in the Company Administrator preset; self-approval is refused by the service and by PostgreSQL.
        new("company.fiscalreopen", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Approve]),
        // Chart of Accounts (Phase 3.2A, system migration 0010): company-wide only (the chart belongs to the whole company). Re-coding an account and moving it in the
        // tree are separate, controlled permissions; configuring the automatic code assignment is another.
        new("company.accounts", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Activate, PermissionAction.Recode, PermissionAction.Restructure, PermissionAction.Configure]),
        // General Ledger foundation (Phase 3.2B, system migration 0011), company-wide only. Numbering: view the rules, configure them.
        new("company.numbering", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure, PermissionAction.Export]),
        // Exchange rates: manual company-wide master data; entering a rate is the only write (append-only history).
        new("company.exchangerates", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create]),
        // Cost centers: company-wide, like the chart of accounts; re-coding and restructuring are separate, controlled permissions.
        new("company.costcenters", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Activate, PermissionAction.Recode, PermissionAction.Restructure]),
        // Approval policies (configuration only). Approving a DOCUMENT is a separate journal permission (slice S5) that is never in the Company Administrator preset.
        new("company.approvalpolicies", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Activate]),
        // Journal (slice S5): branch-scoped. Approve is NOT in the Company Administrator preset (separation of duties; it belongs to Journal Approver and custom roles).
        // Posting into a Soft Closed period and overriding an exchange rate are separate company-wide permissions.
        new("company.journal", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Submit, PermissionAction.Approve, PermissionAction.Post, PermissionAction.Reverse], AcceptsCostCenter: true),
        new("company.journalsoftclosed", ScopeKind.Company, [PermissionAction.Post]),
        new("company.journalrate", ScopeKind.Company, [PermissionAction.Override]),
        new("company.ledgersettings", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure]),
        // Ledger reports (slice S6): branch-scoped (a branch grant sees only its own branches); export is separate.
        new("company.ledgerreports", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Export], AcceptsCostCenter: true),
        // Cost-center accounting policies (3.2C S1): which accounts require a cost center and which branches a cost center is eligible for. Company-wide.
        new("company.costcenterpolicies", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure]),
        // Fiscal-year closing and opening balances (3.2C S3): view/preview, configure the profit and loss account, generate the closing/opening entries (create), and reverse them. Company-wide.
        new("company.fiscalclosing", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure, PermissionAction.Create, PermissionAction.Reverse]),
        // Generic import framework (3.2D): staging, validation, dry run, independent approval and application of imported data. Company-wide; each adapter additionally requires its own business permission.
        new("company.imports", ScopeKind.Company, [PermissionAction.View, PermissionAction.Upload, PermissionAction.Configure, PermissionAction.Submit, PermissionAction.Approve, PermissionAction.Apply, PermissionAction.Cancel]),
        // Financial statements (3.3): profit and loss, balance sheet, trading account. Branch-scoped like the ledger reports (a branch grant sees only its own branches); export is separate. Distinct from the ledger-report permissions.
        new("company.financialstatements", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Export], AcceptsCostCenter: true),
        // The classification (statement mapping) that decides where each account appears in the statements. Company-wide; changing it is audited and creates a new version.
        new("company.statementmapping", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure]),
        // Inventory master data (3.4): company-wide (item data is not owned by a branch or warehouse). Stock movement permissions belong to the later stock phase.
        new("company.units", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Activate]),
        new("company.itemgroups", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Activate]),
        new("company.items", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Activate]),
        new("company.barcodes", ScopeKind.Company, [PermissionAction.Create, PermissionAction.Activate]),
        new("company.inventorysettings", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure]),
        // Stock movement documents (3.5): warehouse-scoped like warehouses (a warehouse grant reaches only that warehouse, a company grant all of them; no inheritance from branches). A transfer needs the permission on BOTH warehouses.
        // Approve is held by the Company Administrator preset, but separation of duties (the approver is never the submitter) is enforced by the service AND by PostgreSQL.
        // Inventory accounting configuration (3.7A): which ledger accounts hold inventory and take the other side of stock movements. Company-wide; configuring it is audited and versioned.
        new("company.inventoryaccounting", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure]),
        // Phase 3.8B-3: negativeexception = approve the negative-stock exception of an issue document of the warehouse (never the creator; never the poster; system migration 0022)
        new("company.stockdocs", ScopeKind.Warehouse, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Submit, PermissionAction.Approve, PermissionAction.Cancel, PermissionAction.Post, PermissionAction.Reverse, PermissionAction.NegativeException]),
        // Export (Phase 3.8E, owner decision of 2026-12-02 section 4, D-339): a SEPARATE warehouse-scoped export permission of the stock reports. It is in NO preset role (the Company Administrator is not widened); a company
        // administrator may assign it explicitly through the ordinary role model. It never replaces the view permission: the export endpoint requires BOTH, per warehouse.
        new("company.stockbalance", ScopeKind.Warehouse, [PermissionAction.View, PermissionAction.Export]),
        // Phase 3.8C slice S3b (D-483; design 5.3, D-256 CQ-5): correct = the ONE privileged, reasoned and audited change of the expiry date of a lot or serial (a new append-only correction row; the register date never changes). Company-wide because a lot
        // and a serial keep one identity across warehouses. The resource is privileged (D-096) and NO preset role holds the code (the Company Administrator is not widened); a preset or grant path is its own reviewed change.
        new("company.stockexpiry", ScopeKind.Company, [PermissionAction.Correct]),
        // Phase 3.8C slice S3a (D-486): view = the balance-by-lot/serial read with the derived expiry state; configure = the company "expiring soon" window. Company-wide (a lot and a serial keep one identity across warehouses, so the
        // read is not warehouse-restricted); privileged (D-096) and NO preset role holds either code (fail-closed; the Company Administrator is not widened).
        new("company.stocktracking", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure, PermissionAction.Export]),
        // Phase 3.8C slice S4b (D-485, CQ-14 (a)): the tracking reassignment document (quantity-only move between lots of one item and warehouse). Company-wide; privileged (D-096: it changes which lot holds stock, hence what can be dispatched) and NO preset role
        // holds any of the four codes (fail-closed; the Company Administrator is not widened). Approve = approve AND post (one act); the approver must differ from creator, last editor and submitter (service and database).
        new("company.stockreassignment", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Submit, PermissionAction.Approve]),
        // Compensation plans of a back-dated stock event (Phase 3.8D step 5): warehouse-scoped on the plan's root warehouse. Create = write a plan from the read-only planner output; Approve = approve or reject a plan
        // (never the creator, last editor or submitter of the plan or of the event document: service AND PostgreSQL). The resource is privileged (D-096) and NO preset role holds either code (owner decision X4 is open).
        new("company.compensationplans", ScopeKind.Warehouse, [PermissionAction.Create, PermissionAction.Approve, PermissionAction.Execute]),   // Phase 3.8D E3: execute is catalog-only, privileged, held by no preset (X4 open)
        // Stocktake (3.8B-1): warehouse-scoped like stock documents; the approver is never the submitter (service AND PostgreSQL). Counting and approving create no stock movement.
        new("company.stocktake", ScopeKind.Warehouse, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Submit, PermissionAction.Approve, PermissionAction.Cancel]),
        // Party registry (3.9A, system migration 0023): company-wide. View the local parties and the shared identity they are linked to; create a local party (which proposes its shared identity);
        // update the company-local fields; submit a proposal to change shared data (or to propose again after a rejection); configure = synchronize the request log and run the reconciliation.
        // No company permission approves: the central approval belongs to identity administrators (docs/PHASE-3.9A.md D1).
        new("company.parties", ScopeKind.Company, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Submit, PermissionAction.Configure]),
        // Tax engine configuration (3.10, system migration 0024): company-wide. View taxes, rate versions, classes, rules and the rounding policy; configure = create and change them (audited; rate and policy versions are append-only).
        new("company.tax", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure]),
        new("company.partyroles", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure]),
        new("company.salesreps", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure]),
        new("company.pricing", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure, PermissionAction.Override]),
        // Commercial documents (3.13 S1a, system migration 0028): BRANCH-scoped like the journal (SRS 3.5, 4.2). Approve (S1b; it also covers rejection) is NOT in the Company Administrator preset (separation of duties, like the journal approver): it belongs to the Commercial Approver preset role (system migration 0029), which is granted offline (AccessService.GrantCommercialApproverOfflineAsync) or copied into custom roles.
        new("company.commercialdocs", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Submit, PermissionAction.Approve, PermissionAction.Cancel, PermissionAction.Close, PermissionAction.Flow]),   // Close = the short-close action (D-201). NOT in the Company Administrator preset (X4-PRESET-ROLE, D-254, Option A: existing roles are not widened): it is held by the dedicated preset Commercial Document Closer (system migration 0041), assigned offline only
        new("company.attachments", ScopeKind.Company, [PermissionAction.View, PermissionAction.Upload, PermissionAction.Delete]),
        new("company.attachmentssensitive", ScopeKind.Company, [PermissionAction.View, PermissionAction.Upload]),
        new("company.attachmentquota", ScopeKind.Company, [PermissionAction.Configure]),   // owner decision Q1 (2026-12-11): dedicated permission to request or approve an INCREASE of the attachment storage quota; granted to NO preset role
        // Retention of REMOVED attachments (Phase R, decision D-082): the policy, legal holds and (R2) purge. Company-wide. Approve (approving a policy version, revoking it, releasing a legal hold, approving a purge
        // plan) is NOT in the Company Administrator preset: it belongs to the Retention Approver preset (a sensitive grant, offline through the administrative tool; separation of duties).
        new("company.attachmentretention", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure, PermissionAction.Hold, PermissionAction.Approve, PermissionAction.Execute]),
        // Cash and bank accounts (Phase 3.14 slice S1, docs/PHASE-3.14.md, D-155/D-211): BRANCH-scoped (a cashbox belongs to a branch). Update and activate are privileged (they redirect where money is paid: D-096); the FULL bank account
        // number needs the separate privileged resource (the attachments precedent) on the account's branch. Granting these codes to the preset roles is a system migration that waits for the owner's answer on the preset pattern.
        new("company.cashaccounts", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Activate]),
        new("company.cashaccountssensitive", ScopeKind.Branch, [PermissionAction.View]),
        // Cash vouchers (Phase 3.14 slice S2a, docs/PHASE-3.14.md section 6, D-156): BRANCH-scoped (a voucher belongs to the branch of its cash or bank account). S2a carries ONLY the actions that have a route: view, create, update,
        // submit (and withdraw) and cancel. Approve and reverse, which the plan names for this resource, arrive with the slice that implements them (S2b, behind the D-214 review gate): a code without a route is not created early.
        // In no preset role (the Company Administrator is not widened, X4-PRESET-ROLE Option A): a preset for these codes is a system migration with its own review.
        new("company.cashvouchers", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Submit, PermissionAction.Approve, PermissionAction.Cancel, PermissionAction.Reverse]),   // Phase 3.14 S2b (D-522): approve (privileged by action) and reverse (privileged, PrivilegedPermissions); both INERT behind the D-214 gate and in no preset
        // Cash transfers (Phase 3.14 slice S3a, docs/PHASE-3.14.md sections 5b and 6, D-211 Q7, D-269): BRANCH-scoped (a transfer belongs to the one branch of its two accounts). Only the actions that have a route: view, create, update,
        // submit and cancel; approve and reverse arrived with S3b (behind the D-214 review gate). In no preset role (the Company Administrator is not widened, X4-PRESET-ROLE Option A).
        new("company.cashtransfers", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Submit, PermissionAction.Approve, PermissionAction.Cancel, PermissionAction.Reverse]),   // Phase 3.14 S3b: approve (privileged by action) and reverse (privileged, PrivilegedPermissions); both INERT behind the D-214 gate and in no preset
        // Purchasing (Phase 3.15 slice S1, docs/PHASE-3.15.md section 6, D-280): BRANCH-scoped (a purchase document belongs to its branch). Only the actions that have a service in S1: view the purchase details of a document and update them
        // (header and entered prices); create, submit, approve, cancel and close arrive with the slices that implement them (a code without a route is not created early). Entering or overriding a price is its OWN privileged
        // resource (company.purchasing.pricing). In no preset role (the Company Administrator is not widened, X4-PRESET-ROLE Option A): the plan's inert condition, nobody can obtain these codes today.
        new("company.purchasing", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Update]),
        new("company.purchasing.pricing", ScopeKind.Branch, [PermissionAction.Update]),
        // Sales foundation (Phase 3.16 slice S1, docs/PHASE-3.16.md section 5): BRANCH-scoped (a sales document belongs to its branch). Only the actions that have a service in S1: view the sales details of a document and update them
        // (reference, customer reference, representative). Update is privileged (PrivilegedAccess). In no preset role (the Company Administrator is not widened, X4-PRESET-ROLE Option A, the D-268 pattern): nobody can obtain these codes today.
        new("company.sales", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Update]),
        // Purchase accounting mapping (Phase 3.15 slice S4a, docs/PHASE-3.15-S4A-PLAN.md, D-313 Q-P1 A, plan section 6 name `company.purchasemappings`): COMPANY-scoped (one mapping per company). View, configure (draft, edit, submit, cancel) and
        // approve (approve, reject). CATALOG ONLY: no migration, in NO preset role (the Company Administrator is not widened, D-254; a test proves it); the whole resource is privileged (PrivilegedAccess). INERT: no route and no consumer exists in S4a.
        new("company.purchasemappings", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure, PermissionAction.Approve]),
        // Cheque register read (Phase 3.19 read slice, docs/api-contracts/cheques-receivables-read.md): BRANCH-scoped (a cheque belongs to its branch). View (list, due-soon, detail) plus the catalogue-only register and transition codes of CU-1 (D-642), named per the D-637 answer to Q-CHQ-4 (no route enforces them; no stop, settle-approve or policy code: those stay owner questions). CATALOG ONLY: no migration, in NO preset role (the Company Administrator is not widened, X4-PRESET-ROLE Option A; a test proves it): nobody can obtain this code until a reviewed preset migration.
        new("company.cheques", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Register, PermissionAction.Transition]),
        // Receivables read (Phase 3.17 read slice, docs/PHASE-3.17.md section 6 "company.receivables.read family"): BRANCH-scoped (an open item belongs to its branch; totals only count the branches the caller holds). View only: open items and ageing.
        // CATALOG ONLY: no migration, in NO preset role (the Company Administrator is not widened; a test proves it).
        new("company.receivables", ScopeKind.Branch, [PermissionAction.View]),
        // LW-M14 wiring (T-ADM-003 step 2, lead decision D-638 under D-048; CATALOG ONLY: no migration, in NO preset role, the Company Administrator is not widened):
        // company.documentreports.export (BRANCH, ordinary; enforced on the csv/xlsx/pdf export of the document movement and daily transaction reports: the complete csv/xlsx/pdf dataset of the document movement and daily transaction reports) and company.allocations.view (BRANCH scope, PRIVILEGED until the owner reconciles Q-AR-002 Answer vs Reconciled line: the allocation read surface).
        // The Export action added to company.numbering (ordinary), company.reconciliation (privileged: the resource is) and company.stocktracking (privileged, COMPANY scope: a warehouse restriction is NOT available in this resource) is catalogue-only too.
        new("company.documentreports", ScopeKind.Branch, [PermissionAction.Export]),
        // Allocation codes (owner final Q-AR-002 resolution, D-637; lead decision D-638): BRANCH scope, CATALOG ONLY (no migration, in NO preset role, Company Administrator not widened). company.allocations.view and .allocate are ordinary (resource ordinary);
        // the sub-resource company.allocations.unallocate is ordinary at resource level with .request ordinary and .approve PRIVILEGED BY ACTION (PermissionAction.Approve is privileged on every resource, no per-code list needed). Only .view has a (read) route today.
        new("company.allocations", ScopeKind.Branch, [PermissionAction.View, PermissionAction.Allocate]),
        new("company.allocations.unallocate", ScopeKind.Branch, [PermissionAction.Request, PermissionAction.Approve]),
        // Permission prerequisites of the Local Batch 1 milestones (D-639; lead decision under D-048): CATALOG ONLY (no migration, no SQL, in NO preset role, Company Administrator not widened, no route enforces any of them yet).
        // company.migration.analyze (COMPANY scope, PRIVILEGED: the resource is in PrivilegedResources because Analyze is not a privileged action; D-096 when in doubt privileged, Q-MIG-002): the read-only migration analysis of Phase 3.27 M2b.
        new("company.migration", ScopeKind.Company, [PermissionAction.Analyze, PermissionAction.Prepare, PermissionAction.Approve, PermissionAction.Apply, PermissionAction.Accept]),
        // company.reservations.{view,create,release} (WAREHOUSE scope like company.stockbalance, ordinary; docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md section 7, D-257): there is deliberately NO override code (Q-INV-006 / Q-R7: a reservation is never overridden; a release is the explicit audited path).
        new("company.reservations", ScopeKind.Warehouse, [PermissionAction.View, PermissionAction.Create, PermissionAction.Release]),
        // company.exchangerates.closing.approve (COMPANY scope; privileged BY ACTION): the independent confirmation of a closing rate (Phase 3.18 slice (c), F18 maker-checker; entering the rate stays company.exchangerates.create). Q-FX-006 (exchangeability, multiple official rates) is OPEN: no code for it.
        new("company.exchangerates.closing", ScopeKind.Company, [PermissionAction.Approve]),
        // company.backdatedposting.override (COMPANY scope, PRIVILEGED by action and by resource): the dedicated back-date permission of Q-ACC-008 option C (D-554 precedent); it never bypasses a closed period (company.journalsoftclosed.post / the fiscal rules stay separate).
        new("company.backdatedposting", ScopeKind.Company, [PermissionAction.Override]),
        // CU-1 remaining catalogue-only codes of the Local Batch 1 milestones LW-M21..LW-M27 (D-642; lead decision under D-048): CATALOG ONLY (no migration, no SQL, in NO preset role, Company Administrator not widened, no route enforces any of them).
        // Migration duties (docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md section 4.1, D-578): company.migration.{prepare,approve,apply,accept} on the privileged resource company.migration, and the duty-profile change on the sub-resource company.migration.profile (request, approve), also privileged.
        new("company.migration.profile", ScopeKind.Company, [PermissionAction.Request, PermissionAction.Approve]),
        // FX period-end remeasurement (Phase 3.18 F18, D-554 pattern; maker-checker): run request (ordinary at resource level) and run approval (privileged by action); the account classification (F7) decides which balances are remeasured: privileged resource. Q-FX-006 (exchangeability, several official rates) is OPEN and gets NO code.
        new("company.fxrevaluation", ScopeKind.Company, [PermissionAction.Request, PermissionAction.Approve]),
        new("company.fxclassification", ScopeKind.Company, [PermissionAction.Configure]),
        // Report designer (Phase 3.25, Q-RPT-005; moved from the file-local ReportDesignerPermissions list): COMPANY scope, PRIVILEGED resource (Q-RPT-005 via D-637, PRESET-MATRIX A8); running a design additionally needs the base report's own permission (enforced by the producers).
        new("company.reportdesigner", ScopeKind.Company, [PermissionAction.Design, PermissionAction.Run, PermissionAction.Share]),
        // Company mode policy per business flow (Phase 3.13 G7, D-313, D-314, D-317): COMPANY-scoped (a policy governs every branch). View, configure (create, edit, submit and cancel a draft) and approve (approve or reject). The design named the
        // draft permission "manage"; the catalog has no such action and "configure" is the existing action for company-level configuration (retention, parties). In NO preset role (the Company Administrator is not widened, X4-PRESET-ROLE Option A):
        // nobody can obtain these codes until a reviewed preset migration (D-254); the whole resource is privileged (PrivilegedAccess).
        new("company.flowmode", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure, PermissionAction.Approve]),
        // Commercial reconciliation report (Phase 3.13 slice S4-R1, D-318): COMPANY-wide (the report spans every branch; a branch-scoped grant is never enough). View only (the report is read-only). In no preset role (the Company
        // Administrator is not widened): nobody can obtain it today; a preset is its own reviewed change (D-254). Listed explicitly as a privileged resource in PrivilegedAccess.
        new("company.reconciliation", ScopeKind.Company, [PermissionAction.View, PermissionAction.Import, PermissionAction.Match, PermissionAction.Review, PermissionAction.Acknowledge, PermissionAction.Export]),
        // LW-M12 intake (M-B CATALOG-REQUEST): bank reconciliation session codes import, match, review and acknowledge on the same privileged company resource (close and decide are NOT registered: owner-open N-320-2..5). In NO preset role.
        // LW-M12 intake (M-B): recurring documents, view and retry of a failed run. COMPANY-scoped, in NO preset role; the resource is not listed in OrdinaryResources, so it is privileged (fail-closed).
        new("company.recurring", ScopeKind.Company, [PermissionAction.View, PermissionAction.Retry, PermissionAction.Create, PermissionAction.Update, PermissionAction.Skip]),
        // LW-M12 intake (M-A CATALOG-REQUEST): print templates design, publish, retire and print. COMPANY-scoped, in NO preset role (the endpoints answer 501 print_not_enabled until all four exist in the catalog; now they do, but nobody holds them).
        // Publish and retire are privileged (PrivilegedAccess); design and print are ordinary.
        new("company.printtemplates", ScopeKind.Company, [PermissionAction.Design, PermissionAction.Publish, PermissionAction.Retire, PermissionAction.Print]),
        // Commercial accounting mapping and recognition policies (Phase 3.13 S4a, D-322): COMPANY-scoped (one mapping per company). View, configure (draft, edit, submit, cancel) and approve (approve, reject). In NO preset role (the Company
        // Administrator is not widened): nobody can obtain them until a reviewed preset migration (D-254); the whole resource is privileged (PrivilegedAccess).
        new("company.commercialaccounting", ScopeKind.Company, [PermissionAction.View, PermissionAction.Configure, PermissionAction.Approve, PermissionAction.Recreate]),
        // S4d3-5j (owner decision P1-2 of D-471, D-473): `company.commercialaccounting.recreate`, the manual re-creation of a CANCELLED cost of goods sold reclassification journal. CATALOG ONLY: no migration, in NO preset role (a test proves it), independent of the view, configure,
        // approve, journal and posting permissions; the resource is already privileged, so the code is privileged too.
    ]);

    public static class Codes
    {
        public const string MembersView = "access.members.view";
        public const string MembersCreate = "access.members.create";
        public const string MembersDelete = "access.members.delete";
        public const string RolesView = "access.roles.view";
        public const string RolesCreate = "access.roles.create";
        public const string RolesUpdate = "access.roles.update";
        public const string RolesDelete = "access.roles.delete";
        public const string AssignmentsView = "access.assignments.view";
        public const string AssignmentsCreate = "access.assignments.create";
        public const string AssignmentsDelete = "access.assignments.delete";
        public const string AuditView = "access.audit.view";
        public const string MfaPolicyView = "access.mfapolicy.view";
        public const string MfaPolicyUpdate = "access.mfapolicy.update";
        public const string ProfileView = "company.profile.view";
        public const string ProfileUpdate = "company.profile.update";
        public const string SettingsView = "company.settings.view";
        public const string SettingsUpdate = "company.settings.update";
        public const string CurrenciesView = "company.currencies.view";
        public const string CurrenciesUpdate = "company.currencies.update";
        public const string ConfigView = "company.config.view";
        public const string BranchesView = "company.branches.view";
        public const string BranchesUpdate = "company.branches.update";
        public const string BranchCreate = "company.branchstructure.create";
        public const string BranchActivate = "company.branchstructure.activate";
        public const string BranchDesignate = "company.branchstructure.designate";
        public const string WarehousesView = "company.warehouses.view";
        public const string WarehousesUpdate = "company.warehouses.update";
        public const string WarehouseCreate = "company.warehousestructure.create";
        public const string WarehouseActivate = "company.warehousestructure.activate";
        public const string FiscalYearsView = "company.fiscalyears.view";
        public const string FiscalYearsCreate = "company.fiscalyears.create";
        public const string FiscalYearsClose = "company.fiscalyears.close";
        public const string FiscalPeriodsClose = "company.fiscalperiods.close";
        public const string FiscalPeriodsFinalClose = "company.fiscalperiods.finalclose";
        public const string FiscalPeriodsReopen = "company.fiscalperiods.reopen";
        public const string FiscalReopenView = "company.fiscalreopen.view";
        public const string FiscalReopenRequest = "company.fiscalreopen.create";
        public const string FiscalReopenApprove = "company.fiscalreopen.approve";
        public const string AccountsView = "company.accounts.view";
        public const string AccountsCreate = "company.accounts.create";
        public const string AccountsUpdate = "company.accounts.update";
        public const string AccountsActivate = "company.accounts.activate";
        public const string AccountsRecode = "company.accounts.recode";
        public const string AccountsRestructure = "company.accounts.restructure";
        public const string AccountsConfigure = "company.accounts.configure";
        public const string NumberingView = "company.numbering.view";
        public const string NumberingConfigure = "company.numbering.configure";
        public const string ExchangeRatesView = "company.exchangerates.view";
        public const string ExchangeRatesCreate = "company.exchangerates.create";
        public const string CostCentersView = "company.costcenters.view";
        public const string CostCentersCreate = "company.costcenters.create";
        public const string CostCentersUpdate = "company.costcenters.update";
        public const string CostCentersActivate = "company.costcenters.activate";
        public const string CostCentersRecode = "company.costcenters.recode";
        public const string CostCentersRestructure = "company.costcenters.restructure";
        public const string ApprovalPoliciesView = "company.approvalpolicies.view";
        public const string ApprovalPoliciesCreate = "company.approvalpolicies.create";
        public const string ApprovalPoliciesUpdate = "company.approvalpolicies.update";
        public const string ApprovalPoliciesActivate = "company.approvalpolicies.activate";
        public const string JournalView = "company.journal.view";
        public const string JournalCreate = "company.journal.create";
        public const string JournalUpdate = "company.journal.update";
        public const string JournalSubmit = "company.journal.submit";
        public const string JournalApprove = "company.journal.approve";
        public const string JournalPost = "company.journal.post";
        public const string JournalReverse = "company.journal.reverse";
        public const string JournalSoftClosedPost = "company.journalsoftclosed.post";
        public const string JournalRateOverride = "company.journalrate.override";
        public const string LedgerSettingsView = "company.ledgersettings.view";
        public const string LedgerSettingsConfigure = "company.ledgersettings.configure";
        public const string LedgerReportsView = "company.ledgerreports.view";
        public const string LedgerReportsExport = "company.ledgerreports.export";
        public const string FinancialStatementsView = "company.financialstatements.view";
        public const string FinancialStatementsExport = "company.financialstatements.export";
        public const string StatementMappingView = "company.statementmapping.view";
        public const string StatementMappingConfigure = "company.statementmapping.configure";
        public const string UnitsView = "company.units.view";
        public const string UnitsCreate = "company.units.create";
        public const string UnitsUpdate = "company.units.update";
        public const string UnitsActivate = "company.units.activate";
        public const string ItemGroupsView = "company.itemgroups.view";
        public const string ItemGroupsCreate = "company.itemgroups.create";
        public const string ItemGroupsUpdate = "company.itemgroups.update";
        public const string ItemGroupsActivate = "company.itemgroups.activate";
        public const string ItemsView = "company.items.view";
        public const string ItemsCreate = "company.items.create";
        public const string ItemsUpdate = "company.items.update";
        public const string ItemsActivate = "company.items.activate";
        public const string BarcodesCreate = "company.barcodes.create";
        public const string BarcodesActivate = "company.barcodes.activate";
        public const string InventorySettingsView = "company.inventorysettings.view";
        public const string InventorySettingsConfigure = "company.inventorysettings.configure";
        public const string InventoryAccountingView = "company.inventoryaccounting.view";
        public const string InventoryAccountingConfigure = "company.inventoryaccounting.configure";
        public const string StockDocsView = "company.stockdocs.view";
        public const string StockDocsCreate = "company.stockdocs.create";
        public const string StockDocsUpdate = "company.stockdocs.update";
        public const string StockDocsSubmit = "company.stockdocs.submit";
        public const string StockDocsApprove = "company.stockdocs.approve";
        public const string StockDocsCancel = "company.stockdocs.cancel";
        public const string StockDocsPost = "company.stockdocs.post";
        public const string StockDocsReverse = "company.stockdocs.reverse";
        public const string StockDocsNegativeException = "company.stockdocs.negativeexception";
        public const string StockBalanceView = "company.stockbalance.view";
        public const string StockBalanceExport = "company.stockbalance.export";
        public const string StockExpiryCorrect = "company.stockexpiry.correct";
        public const string StockTrackingView = "company.stocktracking.view";
        public const string StockTrackingConfigure = "company.stocktracking.configure";
        public const string StockReassignmentView = "company.stockreassignment.view";
        public const string StockReassignmentCreate = "company.stockreassignment.create";
        public const string StockReassignmentSubmit = "company.stockreassignment.submit";
        public const string StockReassignmentApprove = "company.stockreassignment.approve";
        public const string CompensationPlansCreate = "company.compensationplans.create";
        public const string CompensationPlansApprove = "company.compensationplans.approve";
        public const string CompensationPlansExecute = "company.compensationplans.execute";
        public const string StocktakeView = "company.stocktake.view";
        public const string StocktakeCreate = "company.stocktake.create";
        public const string StocktakeUpdate = "company.stocktake.update";
        public const string StocktakeSubmit = "company.stocktake.submit";
        public const string StocktakeApprove = "company.stocktake.approve";
        public const string StocktakeCancel = "company.stocktake.cancel";
        public const string PartiesView = "company.parties.view";
        public const string PartiesCreate = "company.parties.create";
        public const string PartiesUpdate = "company.parties.update";
        public const string PartiesSubmit = "company.parties.submit";
        public const string PartiesConfigure = "company.parties.configure";
        public const string PricingView = "company.pricing.view";
        public const string PricingConfigure = "company.pricing.configure";
        public const string PricingOverride = "company.pricing.override";
        public const string CommercialView = "company.commercialdocs.view";
        public const string CommercialCreate = "company.commercialdocs.create";
        public const string CommercialUpdate = "company.commercialdocs.update";
        public const string CommercialSubmit = "company.commercialdocs.submit";
        public const string CommercialCancel = "company.commercialdocs.cancel";
        public const string CommercialApprove = "company.commercialdocs.approve";
        public const string CommercialClose = "company.commercialdocs.close";
        public const string TaxView = "company.tax.view";
        public const string TaxConfigure = "company.tax.configure";
        public const string PartyRolesView = "company.partyroles.view";
        public const string PartyRolesConfigure = "company.partyroles.configure";
        public const string SalesRepsView = "company.salesreps.view";
        public const string SalesRepsConfigure = "company.salesreps.configure";
        public const string AttachmentsView = "company.attachments.view";
        public const string AttachmentsUpload = "company.attachments.upload";
        public const string AttachmentsDelete = "company.attachments.delete";
        public const string AttachmentsSensitiveView = "company.attachmentssensitive.view";
        public const string AttachmentsSensitiveUpload = "company.attachmentssensitive.upload";
        public const string AttachmentQuotaConfigure = "company.attachmentquota.configure";
        public const string CashAccountsView = "company.cashaccounts.view";
        public const string CashAccountsCreate = "company.cashaccounts.create";
        public const string CashAccountsUpdate = "company.cashaccounts.update";
        public const string CashAccountsActivate = "company.cashaccounts.activate";
        public const string CashAccountsSensitiveView = "company.cashaccountssensitive.view";
        public const string CashVouchersView = "company.cashvouchers.view";
        public const string CashVouchersCreate = "company.cashvouchers.create";
        public const string CashVouchersUpdate = "company.cashvouchers.update";
        public const string CashVouchersSubmit = "company.cashvouchers.submit";
        public const string CashVouchersCancel = "company.cashvouchers.cancel";
        public const string CashVouchersApprove = "company.cashvouchers.approve";
        public const string CashVouchersReverse = "company.cashvouchers.reverse";
        public const string CashTransfersView = "company.cashtransfers.view";
        public const string CashTransfersCreate = "company.cashtransfers.create";
        public const string CashTransfersUpdate = "company.cashtransfers.update";
        public const string CashTransfersSubmit = "company.cashtransfers.submit";
        public const string CashTransfersCancel = "company.cashtransfers.cancel";
        public const string CashTransfersApprove = "company.cashtransfers.approve";
        public const string CashTransfersReverse = "company.cashtransfers.reverse";
        public const string PurchasingView = "company.purchasing.view";
        public const string PurchasingUpdate = "company.purchasing.update";
        public const string PurchaseMappingsView = "company.purchasemappings.view";
        public const string PurchaseMappingsConfigure = "company.purchasemappings.configure";
        public const string PurchaseMappingsApprove = "company.purchasemappings.approve";
        public const string PurchasingPricingUpdate = "company.purchasing.pricing.update";
        public const string SalesView = "company.sales.view";
        public const string SalesUpdate = "company.sales.update";
        public const string FlowModeView = "company.flowmode.view";
        public const string FlowModeConfigure = "company.flowmode.configure";
        public const string FlowModeApprove = "company.flowmode.approve";
        public const string ReconciliationView = "company.reconciliation.view";
        public const string ChequesView = "company.cheques.view";
        public const string ReceivablesView = "company.receivables.view";
        public const string CommercialAccountingView = "company.commercialaccounting.view";
        public const string CommercialAccountingConfigure = "company.commercialaccounting.configure";
        public const string CommercialAccountingApprove = "company.commercialaccounting.approve";
        public const string CommercialAccountingRecreate = "company.commercialaccounting.recreate";
        public const string RetentionView = "company.attachmentretention.view";
        public const string RetentionConfigure = "company.attachmentretention.configure";
        public const string RetentionHold = "company.attachmentretention.hold";
        public const string RetentionApprove = "company.attachmentretention.approve";
        public const string RetentionExecute = "company.attachmentretention.execute";
        public const string CostCenterPoliciesView = "company.costcenterpolicies.view";
        public const string CostCenterPoliciesConfigure = "company.costcenterpolicies.configure";
        public const string FiscalClosingView = "company.fiscalclosing.view";
        public const string FiscalClosingConfigure = "company.fiscalclosing.configure";
        public const string FiscalClosingCreate = "company.fiscalclosing.create";
        public const string FiscalClosingReverse = "company.fiscalclosing.reverse";
        public const string ImportsView = "company.imports.view";
        public const string ImportsUpload = "company.imports.upload";
        public const string ImportsConfigure = "company.imports.configure";
        public const string ImportsSubmit = "company.imports.submit";
        public const string ImportsApprove = "company.imports.approve";
        public const string ImportsApply = "company.imports.apply";
        public const string ImportsCancel = "company.imports.cancel";
    }

    public Permission Get(string code) =>
        TryGet(code, out var p) ? p : throw new KeyNotFoundException("Unknown permission.");
}

/// <summary>Preset roles shipped with the software (database rows are seeded by migration 0004 and the later versioned migrations, and must match this list).</summary>
public static class PresetRoles
{
    public static readonly Guid CompanyAdministratorId = new("5c1b0f6e-0000-4a00-8000-000000000001");
    public static readonly Guid AccessManagerId = new("5c1b0f6e-0000-4a00-8000-000000000002");
    public static readonly Guid AccessAuditorId = new("5c1b0f6e-0000-4a00-8000-000000000003");
    public static readonly Guid FiscalApproverId = new("5c1b0f6e-0000-4a00-8000-000000000004");
    public static readonly Guid JournalApproverId = new("5c1b0f6e-0000-4a00-8000-000000000005");
    public static readonly Guid ImportApproverId = new("5c1b0f6e-0000-4a00-8000-000000000006");
    public static readonly Guid CommercialApproverId = new("5c1b0f6e-0000-4a00-8000-000000000007");
    public static readonly Guid RetentionApproverId = new("5c1b0f6e-0000-4a00-8000-000000000008");
    /// <summary>X4-PRESET-ROLE (owner Option A, 2026-11-22; plan docs/X4-PRESET-ROLES-PLAN.md): the cash and bank account configuration role. PRIVILEGED (update and activate, D-158). Dedicated preset: Company Administrator is not widened.</summary>
    public static readonly Guid CashAccountManagerId = new("5c1b0f6e-0000-4a00-8000-00000000000a");
    /// <summary>X4-PRESET-ROLE: the role that may read a FULL bank account number. PRIVILEGED (resource company.cashaccountssensitive, D-155, D-158).</summary>
    public static readonly Guid CashAccountSensitiveViewerId = new("5c1b0f6e-0000-4a00-8000-00000000000b");
    /// <summary>X4-PRESET-ROLE (D-254, Option A; plan docs/X4-PRESET-ROLES-PLAN.md section 3.3): the role that may close the remaining quantity of a partially fulfilled commercial document short (D-201). NOT privileged (Close is not a privileged action, the resource is ordinary). Dedicated preset: Company Administrator is not widened. The id ...09 is left to the planned Inventory Cost Approver.</summary>
    public static readonly Guid CommercialDocumentCloserId = new("5c1b0f6e-0000-4a00-8000-00000000000c");
    /// <summary>X4-PRESET-ROLE (D-254 Option A, ODP-03 C; Phase 3.14 follow-up PA-7; system migration 0046, owner-authorized 2026-12-11): approve and reverse of cash vouchers and cash transfers with the view of both. PRIVILEGED. Company Administrator is not widened. Inert: the approval itself stays behind the D-214 gate.</summary>
    public static readonly Guid CashApproverId = new("5c1b0f6e-0000-4a00-8000-00000000000d");
    /// <summary>M2b (Phase 3.27, Q-MIG-002 option A, D-640/D-659; system migration 0049): the read-only migration analysis role, one permission (company.migration.analyze). PRIVILEGED (the resource is privileged). Granted to nobody; Company Administrator is not widened.</summary>
    public static readonly Guid MigrationAnalystId = new("5c1b0f6e-0000-4a00-8000-00000000000e");
    // System migration 0050 (D-677 L-1, D-254 Option A, Q-ADM-001; docs/strategy/c0/OPERATIONAL-PRESET-MATRIX-2026-12-18.md): 31 least-privilege operational presets (ids 0f..2d). Each uses ONE scope kind; none is assigned by the migration; Company Administrator is not widened; company.backdatedposting.override is in no preset.
    public static readonly Guid CashierId = new("5c1b0f6e-0000-4a00-8000-00000000000f");
    public static readonly Guid ChequeClerkId = new("5c1b0f6e-0000-4a00-8000-000000000010");
    public static readonly Guid SalesClerkId = new("5c1b0f6e-0000-4a00-8000-000000000012");
    public static readonly Guid PurchasingClerkId = new("5c1b0f6e-0000-4a00-8000-000000000013");
    public static readonly Guid PurchasePricingManagerId = new("5c1b0f6e-0000-4a00-8000-000000000014");
    public static readonly Guid ReceivablesClerkId = new("5c1b0f6e-0000-4a00-8000-000000000015");
    public static readonly Guid AllocationApproverId = new("5c1b0f6e-0000-4a00-8000-000000000016");
    public static readonly Guid StorekeeperId = new("5c1b0f6e-0000-4a00-8000-000000000017");
    public static readonly Guid CompensationPlannerId = new("5c1b0f6e-0000-4a00-8000-000000000018");
    public static readonly Guid CompensationApproverId = new("5c1b0f6e-0000-4a00-8000-000000000019");
    public static readonly Guid InventoryControllerId = new("5c1b0f6e-0000-4a00-8000-00000000001a");
    public static readonly Guid StockReassignmentApproverId = new("5c1b0f6e-0000-4a00-8000-00000000001b");
    public static readonly Guid PurchaseMappingConfigurerId = new("5c1b0f6e-0000-4a00-8000-00000000001c");
    public static readonly Guid PurchaseMappingApproverId = new("5c1b0f6e-0000-4a00-8000-00000000001d");
    public static readonly Guid FxAccountantId = new("5c1b0f6e-0000-4a00-8000-00000000001e");
    public static readonly Guid FxApproverId = new("5c1b0f6e-0000-4a00-8000-00000000001f");
    public static readonly Guid ReconciliationPreparerId = new("5c1b0f6e-0000-4a00-8000-000000000020");
    public static readonly Guid ReconciliationReviewerId = new("5c1b0f6e-0000-4a00-8000-000000000021");
    public static readonly Guid PrintDesignerId = new("5c1b0f6e-0000-4a00-8000-000000000022");
    public static readonly Guid PrintPublisherId = new("5c1b0f6e-0000-4a00-8000-000000000023");
    public static readonly Guid PrintOperatorId = new("5c1b0f6e-0000-4a00-8000-000000000024");
    public static readonly Guid ReportDesignerId = new("5c1b0f6e-0000-4a00-8000-000000000025");
    public static readonly Guid RecurringOperatorId = new("5c1b0f6e-0000-4a00-8000-000000000026");
    public static readonly Guid MigrationOperatorId = new("5c1b0f6e-0000-4a00-8000-000000000027");
    public static readonly Guid MigrationApproverId = new("5c1b0f6e-0000-4a00-8000-000000000028");
    public static readonly Guid CommercialAccountingConfigurerId = new("5c1b0f6e-0000-4a00-8000-000000000029");
    public static readonly Guid CommercialAccountingApproverId = new("5c1b0f6e-0000-4a00-8000-00000000002a");
    public static readonly Guid FlowModeConfigurerId = new("5c1b0f6e-0000-4a00-8000-00000000002b");
    public static readonly Guid FlowModeApproverId = new("5c1b0f6e-0000-4a00-8000-00000000002c");
    public static readonly Guid AttachmentQuotaAdministratorId = new("5c1b0f6e-0000-4a00-8000-00000000002d");
    public static readonly Guid StockBalanceExporterId = new("5c1b0f6e-0000-4a00-8000-00000000002e");
    public static readonly Guid NumberingExporterId = new("5c1b0f6e-0000-4a00-8000-00000000002f");

    public const string CompanyAdministratorKey = "company-administrator";

    /// <summary>
    /// The cash and bank account permissions (Phase 3.14 slice S1) are in the catalog but are NOT in the Company Administrator preset, and stay out of it (owner decision X4-PRESET-ROLE, Option A, 2026-11-22; lead direction: widening
    /// Company Administrator counts as granting new privileges to existing users; D-158: the sensitive view is not in Company Administrator). They are held by two dedicated presets, Cash Account Manager and Cash Account Sensitive Viewer
    /// (system migration 0036, provisional number), which are assigned offline only. This list is the exclusion that keeps the Company Administrator definition equal to its seed.
    /// </summary>
    private static readonly string[] CashAccountCodes =
        [PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.CashAccountsCreate, PermissionCatalog.Codes.CashAccountsUpdate, PermissionCatalog.Codes.CashAccountsActivate, PermissionCatalog.Codes.CashAccountsSensitiveView];

    /// <summary>
    /// The cash voucher permissions (Phase 3.14 slice S2a) are in the catalog and in NO preset role: the Company Administrator is not widened (X4-PRESET-ROLE, Option A) and a dedicated preset is a system migration with the paired
    /// trigger pattern, which needs its own explicit review (D-254). TODAY NOBODY CAN OBTAIN THESE CODES, and that is the intended fail-closed state of slice S2a: a role is created or granted only by someone who holds its codes
    /// company-wide (<c>AccessService</c>, <c>cannot_grant_permission</c>), the Company Administrator does not hold them, no preset contains them and no administrative-tool command grants them. Cash vouchers are unusable in every
    /// company until a preset or a grant path is approved and built. This list is the exclusion that keeps the Company Administrator definition equal to its seed.
    /// </summary>
    private static readonly string[] CashVoucherCodes =
        [PermissionCatalog.Codes.CashVouchersView, PermissionCatalog.Codes.CashVouchersCreate, PermissionCatalog.Codes.CashVouchersUpdate, PermissionCatalog.Codes.CashVouchersSubmit, PermissionCatalog.Codes.CashVouchersCancel, PermissionCatalog.Codes.CashVouchersApprove, PermissionCatalog.Codes.CashVouchersReverse];

    /// <summary>The cash transfer permissions (Phase 3.14 slice S3a): in the catalog and in NO preset role, exactly like <see cref="CashVoucherCodes"/> (fail-closed: nobody can obtain them today; a preset or grant path is its own reviewed change, D-254).</summary>
    private static readonly string[] CashTransferCodes =
        [PermissionCatalog.Codes.CashTransfersView, PermissionCatalog.Codes.CashTransfersCreate, PermissionCatalog.Codes.CashTransfersUpdate, PermissionCatalog.Codes.CashTransfersSubmit, PermissionCatalog.Codes.CashTransfersCancel, PermissionCatalog.Codes.CashTransfersApprove, PermissionCatalog.Codes.CashTransfersReverse];

    /// <summary>The purchase accounting mapping permissions (Phase 3.15 slice S4a): in the catalog and in NO preset role (fail-closed; no route, no consumer, the Company Administrator is not widened).</summary>
    private static readonly string[] PurchaseMappingCodes =
        [PermissionCatalog.Codes.PurchaseMappingsView, PermissionCatalog.Codes.PurchaseMappingsConfigure, PermissionCatalog.Codes.PurchaseMappingsApprove];

    /// <summary>The purchasing permissions (Phase 3.15 slice S1): in the catalog and in NO preset role, like <see cref="CashVoucherCodes"/> (fail-closed: nobody can obtain them today; a purchasing preset needs the paired-trigger pattern and its own review, D-254).</summary>
    private static readonly string[] PurchasingCodes =
        [PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate, PermissionCatalog.Codes.PurchasingPricingUpdate];

    /// <summary>The sales permissions (Phase 3.16 slice S1): in the catalog and in NO preset role, like <see cref="PurchasingCodes"/> (fail-closed: nobody can obtain them today; a sales preset needs the paired-trigger pattern and its own review, D-254).</summary>
    private static readonly string[] SalesCodes = [PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.SalesUpdate];

    /// <summary>The company mode policy permissions (Phase 3.13 G7): in the catalog and in NO preset role, like <see cref="PurchasingCodes"/> (fail-closed: nobody can obtain them today; a preset needs the paired-trigger pattern and its own review, D-254).</summary>
    private static readonly string[] FlowModeCodes =
        [PermissionCatalog.Codes.FlowModeView, PermissionCatalog.Codes.FlowModeConfigure, PermissionCatalog.Codes.FlowModeApprove];
    /// <summary>The reconciliation report permission (Phase 3.13 slice S4-R1, D-318): in the catalog and in NO preset role (fail-closed).</summary>
    private static readonly string[] ReconciliationCodes = [PermissionCatalog.Codes.ReconciliationView, "company.reconciliation.import", "company.reconciliation.match", "company.reconciliation.review", "company.reconciliation.acknowledge"];
    /// <summary>LW-M12 intake: recurring and print-template permissions are in the catalog and in NO preset role (the Company Administrator is not widened).</summary>
    private static readonly string[] Lwm12Codes = ["company.recurring.view", "company.recurring.retry", "company.printtemplates.design", "company.printtemplates.publish", "company.printtemplates.retire", "company.printtemplates.print"];
    /// <summary>The cheque register and receivables read permissions (Phase 3.19 and 3.17 read slices): in the catalog and in NO preset role (fail-closed; the Company Administrator is not widened).</summary>
    private static readonly string[] ReceivablesChequeCodes = [PermissionCatalog.Codes.ChequesView, PermissionCatalog.Codes.ReceivablesView];
    /// <summary>LW-M14 wiring catalogue-only codes (D-638): in the catalog and in NO preset role (the Company Administrator is not widened; a preset grant needs the owner's exact-hash authorization, D-254).</summary>
    /// <summary>Permission prerequisites of the Local Batch 1 milestones (D-639, catalogue only): in the catalog and in NO preset role (the Company Administrator is not widened; a grant needs the owner's exact-hash authorization, D-254).</summary>
    /// <summary>CU-1 remaining catalogue-only codes (D-642): in the catalog and in NO preset role (the Company Administrator is not widened; a grant needs the owner's exact-hash authorization, D-254).</summary>
    private static readonly string[] Cu1Codes = ["company.migration.prepare", "company.migration.approve", "company.migration.apply", "company.migration.accept", "company.migration.profile.request", "company.migration.profile.approve", "company.fxrevaluation.request", "company.fxrevaluation.approve", "company.fxclassification.configure", "company.reportdesigner.design", "company.reportdesigner.run", "company.reportdesigner.share", "company.commercialdocs.flow", "company.cheques.register", "company.cheques.transition", "company.recurring.create", "company.recurring.update", "company.recurring.skip"];
    private static readonly string[] PermPrereqCodes = ["company.migration.analyze", "company.reservations.view", "company.reservations.create", "company.reservations.release", "company.exchangerates.closing.approve", "company.backdatedposting.override"];
    private static readonly string[] Lwm14ExportCodes = ["company.documentreports.export", "company.numbering.export", "company.allocations.view", "company.allocations.allocate", "company.allocations.unallocate.request", "company.allocations.unallocate.approve", "company.reconciliation.export", "company.stocktracking.export"];
    /// <summary>The stock report export permission (Phase 3.8E, owner decision 2026-12-02 section 4, D-339): in the catalog and in NO preset role (assigned explicitly by a company administrator).</summary>
    private static readonly string[] StockBalanceExportCodes = [PermissionCatalog.Codes.StockBalanceExport];
    /// <summary>The expiry correction permission (Phase 3.8C S3b, D-483): in the catalog and in NO preset role (fail-closed; the Company Administrator is not widened).</summary>
    private static readonly string[] StockExpiryCodes = [PermissionCatalog.Codes.StockExpiryCorrect, PermissionCatalog.Codes.StockTrackingView, PermissionCatalog.Codes.StockTrackingConfigure,
         PermissionCatalog.Codes.StockReassignmentView, PermissionCatalog.Codes.StockReassignmentCreate, PermissionCatalog.Codes.StockReassignmentSubmit, PermissionCatalog.Codes.StockReassignmentApprove];
    /// <summary>The commercial accounting mapping permissions (Phase 3.13 S4a, D-322): in the catalog and in NO preset role (fail-closed).</summary>
    private static readonly string[] CommercialAccountingCodes =
        [PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingConfigure, PermissionCatalog.Codes.CommercialAccountingApprove, PermissionCatalog.Codes.CommercialAccountingRecreate];

    public static IReadOnlyDictionary<Guid, (string Key, IReadOnlySet<string> Permissions)> Definitions { get; } =
        new Dictionary<Guid, (string, IReadOnlySet<string>)>
        {
            // The approval of exceptional reopenings is deliberately outside this preset (segregation of duties); it belongs to Fiscal Approver.
            [CompanyAdministratorId] = (CompanyAdministratorKey, PermissionCatalog.Default.All.Select(p => p.Code).Except([PermissionCatalog.Codes.AttachmentQuotaConfigure, PermissionCatalog.Codes.FiscalReopenApprove, PermissionCatalog.Codes.JournalApprove, PermissionCatalog.Codes.ImportsApprove, PermissionCatalog.Codes.CommercialApprove, PermissionCatalog.Codes.RetentionApprove, PermissionCatalog.Codes.CommercialClose, .. CashAccountCodes, .. CashVoucherCodes, .. CashTransferCodes, .. PurchasingCodes, .. SalesCodes, .. PurchaseMappingCodes, .. FlowModeCodes, .. CommercialAccountingCodes, .. ReconciliationCodes, .. Lwm12Codes, .. ReceivablesChequeCodes, .. StockBalanceExportCodes, .. Lwm14ExportCodes, .. PermPrereqCodes, .. Cu1Codes, .. StockExpiryCodes, PermissionCatalog.Codes.CompensationPlansCreate, PermissionCatalog.Codes.CompensationPlansApprove, PermissionCatalog.Codes.CompensationPlansExecute]).ToHashSet()),
            [AccessManagerId] = ("access-manager", new HashSet<string>
            {
                PermissionCatalog.Codes.MembersView, PermissionCatalog.Codes.MembersCreate, PermissionCatalog.Codes.MembersDelete,
                PermissionCatalog.Codes.RolesView,
                PermissionCatalog.Codes.AssignmentsView, PermissionCatalog.Codes.AssignmentsCreate, PermissionCatalog.Codes.AssignmentsDelete,
            }),
            [FiscalApproverId] = ("fiscal-approver", new HashSet<string>
            {
                PermissionCatalog.Codes.FiscalReopenApprove, PermissionCatalog.Codes.FiscalReopenView, PermissionCatalog.Codes.FiscalYearsView,
            }),
            [JournalApproverId] = ("journal-approver", new HashSet<string> { PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalApprove }),
            [ImportApproverId] = ("import-approver", new HashSet<string> { PermissionCatalog.Codes.ImportsView, PermissionCatalog.Codes.ImportsApprove }),
            [CommercialApproverId] = ("commercial-approver", new HashSet<string> { PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialApprove }),
            [RetentionApproverId] = ("retention-approver", new HashSet<string> { PermissionCatalog.Codes.RetentionView, PermissionCatalog.Codes.RetentionApprove }),
            // X4 (system migration 0036, provisional number): dedicated presets, assigned offline only (grant-cash-account-manager / grant-cash-account-sensitive-viewer). Neither is in Company Administrator.
            [CashAccountManagerId] = ("cash-account-manager", new HashSet<string> { PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.CashAccountsCreate, PermissionCatalog.Codes.CashAccountsUpdate, PermissionCatalog.Codes.CashAccountsActivate }),
            [CashAccountSensitiveViewerId] = ("cash-account-sensitive-viewer", new HashSet<string> { PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.CashAccountsSensitiveView }),
            // X4 (system migration 0041): the short-close preset (D-201), assigned offline only (grant-commercial-document-closer). View is seeded with Close because the action is taken on a document the holder must read (its revision is the
            // precondition of the request), as every approver preset pairs its action with the view of its resource. It holds no create, update, submit, approve or cancel code, and neither it nor the Commercial Approver holds the other's action.
            [CommercialDocumentCloserId] = ("commercial-document-closer", new HashSet<string> { PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialClose }),
            // X4 (system migration 0046, PA-7): the cash approver. Approve and reverse of vouchers and transfers plus the view of both; no create, update, submit or cancel code (separation of duties), no cash account code. Assigned offline only; not in Company Administrator.
            [CashApproverId] = ("cash-approver", new HashSet<string>
            {
                PermissionCatalog.Codes.CashVouchersView, PermissionCatalog.Codes.CashVouchersApprove, PermissionCatalog.Codes.CashVouchersReverse,
                PermissionCatalog.Codes.CashTransfersView, PermissionCatalog.Codes.CashTransfersApprove, PermissionCatalog.Codes.CashTransfersReverse,
            }),
            // M2b (system migration 0049): the migration analyst. Exactly the analyze code; assigned offline only; not in Company Administrator.
            [MigrationAnalystId] = ("migration-analyst", new HashSet<string> { "company.migration.analyze" }),
            // System migration 0050: operational presets (preparer and approver duties in separate presets; see OperationalPresetTests).
            [CashierId] = ("cashier", new HashSet<string> { "company.cashtransfers.cancel", "company.cashtransfers.create", "company.cashtransfers.submit", "company.cashtransfers.update", "company.cashvouchers.cancel", "company.cashvouchers.create", "company.cashvouchers.submit", "company.cashvouchers.update" }),
            [ChequeClerkId] = ("cheque-clerk", new HashSet<string> { "company.cheques.register", "company.cheques.view" }),
            [SalesClerkId] = ("sales-clerk", new HashSet<string> { "company.commercialdocs.flow", "company.sales.update", "company.sales.view" }),
            [PurchasingClerkId] = ("purchasing-clerk", new HashSet<string> { "company.purchasing.update", "company.purchasing.view" }),
            [PurchasePricingManagerId] = ("purchase-pricing-manager", new HashSet<string> { "company.purchasing.pricing.update" }),
            [ReceivablesClerkId] = ("receivables-clerk", new HashSet<string> { "company.allocations.allocate", "company.allocations.unallocate.request", "company.allocations.view", "company.documentreports.export", "company.receivables.view" }),
            [AllocationApproverId] = ("allocation-approver", new HashSet<string> { "company.allocations.unallocate.approve", "company.allocations.view" }),
            [StorekeeperId] = ("storekeeper", new HashSet<string> { "company.reservations.create", "company.reservations.release", "company.reservations.view" }),
            [CompensationPlannerId] = ("compensation-planner", new HashSet<string> { "company.compensationplans.create", "company.compensationplans.execute" }),
            [CompensationApproverId] = ("compensation-approver", new HashSet<string> { "company.compensationplans.approve" }),
            [InventoryControllerId] = ("inventory-controller", new HashSet<string> { "company.stockreassignment.create", "company.stockreassignment.submit", "company.stockreassignment.view", "company.stocktracking.configure", "company.stocktracking.export", "company.stocktracking.view" }),
            [StockReassignmentApproverId] = ("stock-reassignment-approver", new HashSet<string> { "company.stockreassignment.approve", "company.stockreassignment.view" }),
            [PurchaseMappingConfigurerId] = ("purchase-mapping-configurer", new HashSet<string> { "company.purchasemappings.configure", "company.purchasemappings.view" }),
            [PurchaseMappingApproverId] = ("purchase-mapping-approver", new HashSet<string> { "company.purchasemappings.approve", "company.purchasemappings.view" }),
            [FxAccountantId] = ("fx-accountant", new HashSet<string> { "company.fxrevaluation.request" }),
            [FxApproverId] = ("fx-approver", new HashSet<string> { "company.exchangerates.closing.approve", "company.fxrevaluation.approve" }),
            [ReconciliationPreparerId] = ("reconciliation-preparer", new HashSet<string> { "company.reconciliation.export", "company.reconciliation.import", "company.reconciliation.match", "company.reconciliation.view" }),
            [ReconciliationReviewerId] = ("reconciliation-reviewer", new HashSet<string> { "company.reconciliation.acknowledge", "company.reconciliation.review", "company.reconciliation.view" }),
            [PrintDesignerId] = ("print-designer", new HashSet<string> { "company.printtemplates.design" }),
            [PrintPublisherId] = ("print-publisher", new HashSet<string> { "company.printtemplates.publish", "company.printtemplates.retire" }),
            [PrintOperatorId] = ("print-operator", new HashSet<string> { "company.printtemplates.print" }),
            [ReportDesignerId] = ("report-designer", new HashSet<string> { "company.reportdesigner.design", "company.reportdesigner.run", "company.reportdesigner.share" }),
            [RecurringOperatorId] = ("recurring-operator", new HashSet<string> { "company.recurring.create", "company.recurring.retry", "company.recurring.skip", "company.recurring.update", "company.recurring.view" }),
            [MigrationOperatorId] = ("migration-operator", new HashSet<string> { "company.migration.apply", "company.migration.prepare", "company.migration.profile.request" }),
            [MigrationApproverId] = ("migration-approver", new HashSet<string> { "company.migration.accept", "company.migration.approve", "company.migration.profile.approve" }),
            [CommercialAccountingConfigurerId] = ("commercial-accounting-configurer", new HashSet<string> { "company.commercialaccounting.configure", "company.commercialaccounting.view" }),
            [CommercialAccountingApproverId] = ("commercial-accounting-approver", new HashSet<string> { "company.commercialaccounting.approve", "company.commercialaccounting.view" }),
            [FlowModeConfigurerId] = ("flow-mode-configurer", new HashSet<string> { "company.flowmode.configure", "company.flowmode.view" }),
            [FlowModeApproverId] = ("flow-mode-approver", new HashSet<string> { "company.flowmode.approve", "company.flowmode.view" }),
            [AttachmentQuotaAdministratorId] = ("attachment-quota-administrator", new HashSet<string> { "company.attachmentquota.configure" }),
            [StockBalanceExporterId] = ("stock-balance-exporter", new HashSet<string> { "company.stockbalance.export" }),
            [NumberingExporterId] = ("numbering-exporter", new HashSet<string> { "company.numbering.export" }),
            [AccessAuditorId] = ("access-auditor", new HashSet<string>
            {
                PermissionCatalog.Codes.MembersView, PermissionCatalog.Codes.RolesView,
                PermissionCatalog.Codes.AssignmentsView, PermissionCatalog.Codes.AuditView, PermissionCatalog.Codes.ConfigView,
            }),
        };
}

/// <summary>One role grant held by a user: the role's permission codes at an assignment scope.</summary>
public sealed record GrantedRole(Guid AssignmentId, Guid RoleId, ScopeKind Scope, Guid? ScopeId, IReadOnlySet<string> Permissions);

/// <summary>
/// The permissions a user effectively holds in one company, evaluated deny-by-default. Evaluation rules:
/// a permission is held for a target only if some active assignment's role contains it AND the assignment scope covers the target.
/// Company-wide assignments cover every target; Branch/Warehouse assignments cover only their own id.
/// Permissions of company-level resources (<see cref="ScopeKind.Company"/>) are never exercisable through a narrower assignment;
/// a Branch-level resource accepts company-wide or Branch targets/assignments; a Warehouse-level resource accepts company-wide or Warehouse ones.
/// Unknown permission codes and malformed targets are denied.
/// </summary>
public sealed class EffectivePermissions(PermissionCatalog catalog, IReadOnlyList<GrantedRole> grants)
{
    public IReadOnlyList<GrantedRole> Grants { get; } = grants;

    public bool Has(string code, ScopeTarget target)
    {
        if (!catalog.TryGet(code, out var permission) || !target.IsWellFormed) return false;
        // The target must be at a granularity the resource knows (a branch target for a company-level resource is a caller bug: deny).
        if (target.Kind != ScopeKind.Company && target.Kind != permission.Resource.Scope && !(target.Kind == ScopeKind.CostCenter && permission.Resource.AcceptsCostCenter)) return false;
        foreach (var grant in Grants)
        {
            if (!grant.Permissions.Contains(code)) continue;
            if (grant.Scope == ScopeKind.Company) return true;
            if (grant.Scope == target.Kind && grant.ScopeId == target.Id && (permission.Resource.Scope == grant.Scope || (grant.Scope == ScopeKind.CostCenter && permission.Resource.AcceptsCostCenter))) return true;
        }
        return false;
    }

    /// <summary>True when the user holds the permission for every possible target in the company (a company-wide grant).</summary>
    public bool HasCompanyWide(string code) => Has(code, ScopeTarget.Company);

    /// <summary>
    /// "Cannot grant what you do not possess": true when every permission in <paramref name="permissions"/> is held for
    /// every target that a grant at <paramref name="scope"/> would cover. Unknown codes are never possessed.
    /// </summary>
    public bool CanGrant(IEnumerable<string> permissions, ScopeTarget scope)
    {
        foreach (var code in permissions)
        {
            if (!catalog.TryGet(code, out var permission)) return false;
            // Under a narrower assignment, permissions of coarser resources are inert (never exercisable), so granting them escalates nothing.
            if (scope.Kind != ScopeKind.Company && permission.Resource.Scope != scope.Kind && !(scope.Kind == ScopeKind.CostCenter && permission.Resource.AcceptsCostCenter)) continue;
            if (!Has(code, scope)) return false;
        }
        return true;
    }

    public IEnumerable<string> HeldPermissionCodes => Grants.SelectMany(g => g.Permissions).Distinct();
}

/// <summary>
/// Confirms that a branch or warehouse really exists in a company before a scoped assignment may reference it.
/// Branches and warehouses live in the per-company databases (a later phase), so the default implementation refuses
/// everything: scoped assignments fail closed until a real validator is registered.
/// </summary>
public interface IScopeTargetValidator
{
    Task<bool> ExistsAsync(Guid companyId, ScopeKind kind, Guid id, CancellationToken ct);

    /// <summary>
    /// Existence, activity and activation epoch of the target (null = not found or not verifiable: fail closed). The default derives a constant
    /// state from <see cref="ExistsAsync"/> for validators that know no epochs (tests); the production branch validator reads the real epoch.
    /// </summary>
    async Task<ScopeTargetState?> GetStateAsync(Guid companyId, ScopeKind kind, Guid id, CancellationToken ct) =>
        await ExistsAsync(companyId, kind, id, ct) ? new ScopeTargetState(true, 1) : null;
}

/// <summary>The current state of a branch or warehouse as far as access control is concerned. <paramref name="Epoch"/> is its activation epoch.</summary>
public sealed record ScopeTargetState(bool Active, long Epoch);

internal interface IBudgetedScopeTargetValidator
{
    Task<ScopeTargetState?> GetStateAsync(Guid companyId, ScopeKind kind, Guid id, Action reserveCommand, CancellationToken ct);
}

public sealed class DenyAllScopeTargetValidator : IScopeTargetValidator
{
    public static DenyAllScopeTargetValidator Instance { get; } = new();
    public Task<bool> ExistsAsync(Guid companyId, ScopeKind kind, Guid id, CancellationToken ct) => Task.FromResult(false);
}
