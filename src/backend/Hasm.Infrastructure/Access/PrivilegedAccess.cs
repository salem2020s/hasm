namespace Hasm.Infrastructure.Access;

/// <summary>
/// The ONE central definition of "privileged" for MFA enforcement (Phase 4.1, lead decision D-096 under owner decision D-080, fail-closed). A permission or role is privileged when it is the Company Administrator preset
/// or holds ANY permission to manage roles, grants or members, audit, security or approval settings, or any approval/override/reopen/final-close action; when in doubt it counts as privileged.
/// Central (system) administrators are not roles: they are identified by <c>IsIdentityAdministrator</c> and always count. The classification is explicit for every catalog resource, so a resource added to the
/// catalog without a classification is treated as privileged and fails the completeness test until someone classifies it on purpose.
/// </summary>
public static class PrivilegedAccess
{
    /// <summary>Resources whose every action is privileged: role, grant and member management, audit administration, company security settings, approval policies.</summary>
    public static IReadOnlySet<string> PrivilegedResources { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "access.members", "access.roles", "access.assignments", "access.audit", "access.mfapolicy", "company.settings", "company.approvalpolicies",
        // review M3 of PR #133 (when in doubt, privileged): company.attachmentssensitive authorizes the encryption-key rewrap of attachments, and company.journalsoftclosed is override-like (posting into a soft-closed period)
        "company.attachmentssensitive", "company.journalsoftclosed",
        "company.attachmentquota",   // Phase 3.12 remainder (owner decision Q1): a dedicated, no-preset permission whose approval is two-person; classified privileged when in doubt (integration decision, confirmed by the independent review of 2026-12-13)
        // Phase R slice R1: retention policy, legal holds and the approval and execution of attachment deletion are destructive controls (D-096: when in doubt, privileged)
        "company.attachmentretention",
        // Phase 3.14 S1: the full bank account number (a payment-redirection and fraud vector) is sensitive data: the resource is privileged (D-155, the attachments-sensitive precedent)
        "company.cashaccountssensitive",
        // Phase 3.15 S1: entering or overriding a purchase price decides what a purchase is valued at (plan section 6: privileged)
        "company.purchasing.pricing",
        // LW-M12 intake: recurring document view and retry stay privileged (fail-closed, no preset role); the owner may relax them in a reviewed change.
        "company.recurring",
        // Phase 3.15 S4a (D-313 Q-P1 A): the purchase accounting mapping decides which accounts and which tax recoverability every purchase posting will use (D-096: privileged, every action)
        "company.purchasemappings",
        // Phase 3.13 G7: the company mode policy decides which execution modes a business flow may use and so what can move stock (D-096: privileged, every action)
        "company.flowmode",
        // Phase 3.13 S4-R1 (D-318): the company-wide reconciliation report reads every branch's stock, ledger and commercial state (when in doubt, privileged)
        "company.reconciliation",
        // Phase 3.13 S4a (D-322): the commercial accounting mapping decides which accounts and recognition dates every commercial document will use (D-096: privileged, every action)
        "company.commercialaccounting",
        // Phase 3.8D step 5: creating, approving and executing a compensation plan rewrites the cost history of a back-dated event (D-096: when in doubt, privileged)
        "company.compensationplans",
        // Phase 3.8C S3b (D-483): correcting an expiry date can make expired stock dispatchable again (D-096: privileged, every action)
        "company.stockexpiry",
        // Phase 3.8C S3a (D-486): the expiry-state balance read and the "expiring soon" window (D-096: privileged, every action)
        "company.stocktracking",
        // Phase 3.8C S4b (D-485): the tracking reassignment changes which lot holds stock (D-096: privileged, every action)
        "company.stockreassignment",
        // review L2 of PR #172 (when in doubt, privileged): the ledger settings and the cost-center policies configure which controls apply to postings (the journal controls and the cost-center requirement), so changing them changes what the ledger lets through
        "company.ledgersettings", "company.costcenterpolicies",
        // D-639 (catalogue-only prerequisites): the read-only migration analysis and the back-date override.
        "company.migration", "company.backdatedposting",
        // D-642 (CU-1): the duty-profile change of a data migration (maker-checker on the migration safeguards) and the FX account classification (decides which balances are remeasured, Phase 3.18 F7/F18).
        "company.migration.profile", "company.fxclassification",
        // D-642 review H-1 (Q-RPT-005 via D-637, PRESET-MATRIX A8): the report designer resource is privileged, in no preset.
        "company.reportdesigner",
    };

    /// <summary>Individual permissions that are privileged although their resource is ordinary (review M3): <c>company.imports.configure</c> authorizes the import maintenance, including the encryption-key rewrap of imported files.</summary>
    public static IReadOnlySet<string> PrivilegedPermissions { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "company.imports.configure", "company.cashaccounts.update",
        "company.cashaccounts.activate",
        // D-642 delta review: a cheque transition (settle, return) has a money effect and no approve code exists; privileged until Q-CASH-007 is decided (D-096). company.cheques.register stays ordinary.
        "company.cheques.transition",
        // Phase 3.14 S2a: docs/PHASE-3.14.md section 6 lists view, create, submit and cancel of vouchers as ordinary and does NOT classify the voucher's update; its pin sentence (section 8) names "update" among the privileged
        // actions. An unclassified permission is privileged (D-096, when in doubt), so editing a draft voucher counts as privileged until the lead or the owner says otherwise.
        "company.cashvouchers.update",
        // Phase 3.14 S2b (D-522): the privileged voiding action of an approved voucher (docs/PHASE-3.14.md section 6); approve is privileged by action.
        "company.cashvouchers.reverse",
        // Phase 3.14 S3a: the same fail-closed reading for the update of a draft transfer (D-269).
        "company.cashtransfers.update",
        // Phase 3.14 S3b: the privileged voiding action of an approved transfer (docs/PHASE-3.14.md section 6); approve is privileged by action.
        "company.cashtransfers.reverse",
        // Phase 3.15 S1: the same fail-closed reading for editing the purchase details of a draft (docs/PHASE-3.15.md section 6: update is privileged; view is ordinary).
        "company.purchasing.update",
        // Phase 3.16 S1: the same fail-closed reading for editing the sales details of a draft (docs/PHASE-3.16.md section 5: update is privileged; view is ordinary).
        "company.sales.update",
        // LW-M12 intake: publishing or retiring a print template changes what issued documents look like (M-A CATALOG-REQUEST); design and print of company.printtemplates are ordinary.
        "company.printtemplates.publish", "company.printtemplates.retire",
    };

    /// <summary>Resources classified as ordinary at resource level (their privileged ACTIONS, see <see cref="PrivilegedActions"/>, still count). Listing a resource here is a deliberate review decision.</summary>
    public static IReadOnlySet<string> OrdinaryResources { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "company.profile", "company.currencies", "company.config", "company.branches", "company.branchstructure", "company.warehouses", "company.warehousestructure",
        "company.fiscalyears", "company.fiscalperiods", "company.fiscalreopen", "company.accounts", "company.numbering", "company.exchangerates", "company.costcenters",
        "company.journal", "company.journalrate", "company.ledgerreports", "company.fiscalclosing",
        "company.imports", "company.financialstatements", "company.statementmapping", "company.units", "company.itemgroups", "company.items", "company.barcodes",
        "company.inventorysettings", "company.inventoryaccounting", "company.stockdocs", "company.stockbalance", "company.stocktake", "company.parties", "company.tax",
        "company.partyroles", "company.salesreps", "company.pricing", "company.commercialdocs", "company.attachments",
        "company.cashaccounts",
        // Phase 3.14 S2a: view, create, submit and cancel of cash vouchers are ordinary (docs/PHASE-3.14.md section 6); update is listed in PrivilegedPermissions (see there). Approve is privileged by action and reverse is listed in PrivilegedPermissions (S2b).
        "company.cashvouchers",
        // Phase 3.14 S3a: view, create, submit and cancel of cash transfers are ordinary (docs/PHASE-3.14.md section 6); update is listed in PrivilegedPermissions. Approve is privileged by action and reverse is listed in PrivilegedPermissions (S3b).
        "company.cashtransfers",
        // Phase 3.15 S1: view of the purchase details is ordinary; update is in PrivilegedPermissions; company.purchasing.pricing is a privileged resource (PrivilegedResources).
        "company.purchasing",
        // Phase 3.16 S1: view of the sales details is ordinary; update is in PrivilegedPermissions.
        "company.sales",
        // Phase 3.19 and 3.17 read slices: viewing the cheque register and the open items / ageing is ordinary (like the view of cash vouchers and commercial documents); neither resource has any other action.
        "company.cheques", "company.receivables",
        // LW-M12 intake: the print-template resource is ordinary at resource level; publish and retire are listed in PrivilegedPermissions.
        "company.printtemplates",
        // LW-M14 wiring (D-638): the document report export (branch) is ordinary.
        "company.documentreports", "company.allocations", "company.allocations.unallocate",
        // D-639: warehouse-scoped stock reservations (ordinary, no override code) and the closing-rate confirmation sub-resource (Approve is privileged by action).
        "company.reservations", "company.exchangerates.closing",
        // D-642 (CU-1): the FX run request (the maker; the approval is privileged by action).
        "company.fxrevaluation",
    };

    /// <summary>Actions that are privileged on every resource: approving (an approver is a sensitive grant), overriding a control, reopening and final-closing a period, approving the negative-stock exception.</summary>
    public static IReadOnlySet<PermissionAction> PrivilegedActions { get; } = new HashSet<PermissionAction>
    {
        PermissionAction.Approve, PermissionAction.Override, PermissionAction.Reopen, PermissionAction.FinalClose, PermissionAction.NegativeException,
    };

    /// <summary>True when the permission code is privileged. An unknown code, or a code of a resource nobody classified, is privileged (fail closed).</summary>
    public static bool IsPrivilegedPermission(string? code)
    {
        if (!PermissionCatalog.Default.TryGet(code, out var permission)) return true;
        var key = permission.Resource.Key;
        if (PrivilegedResources.Contains(key) || PrivilegedPermissions.Contains(permission.Code)) return true;
        if (!OrdinaryResources.Contains(key)) return true;
        return PrivilegedActions.Contains(permission.Action);
    }

    /// <summary>True when the role is the Company Administrator preset, or holds at least one privileged permission. A role with no permissions is not privileged.</summary>
    public static bool IsPrivilegedRole(Guid? presetRoleId, IEnumerable<string> permissionCodes)
    {
        if (presetRoleId == PresetRoles.CompanyAdministratorId) return true;
        foreach (var code in permissionCodes) if (IsPrivilegedPermission(code)) return true;
        return false;
    }
}
