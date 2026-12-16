namespace Hasm.Infrastructure.SystemDatabase;

// Owner decision 2026-11-21 (Q5 of docs/PHASE-3.8D-RESUME-REVIEW.md). Changing this file is a SAFEGUARD CHANGE: see docs/DEVELOPMENT.md, "Migration guard".
public static partial class MigrationGuard
{
    /// <summary>
    /// SAFEGUARD-CHANGE ALLOWLIST. A migration may replace (CREATE OR REPLACE) a function that an earlier migration created ONLY when
    /// it is listed here. Adding an entry is a safeguard change: it needs an explicit owner approval recorded in the owner-decision
    /// register, an independent security review of the full new function body, and a before/after catalog test (procedure:
    /// docs/DEVELOPMENT.md, "Migration guard"). The entries below (each bound to the checksum of its migration) are the replacements that already existed in applied company
    /// migrations when the rule was introduced; applied migrations are immutable, so they are listed, never rewritten.
    /// </summary>
    public static IReadOnlyList<GuardFunctionReplacement> ApprovedFunctionReplacements { get; } =
    [
        // Company 0009 (general-ledger completion) replaces two functions of company 0008.
        new("0009_company_gl_completion.sql", "28e0cd479177fc2c8d7fef4792d9182d58fc12f5dd01b40190f941e746752f5d", "f_660e4c73",
            "Pre-existing in an applied migration. The classic approval-policy evaluation of 0008 is restricted to policies without risk conditions and without stages, which 0009 introduces and evaluates separately."),
        new("0009_company_gl_completion.sql", "28e0cd479177fc2c8d7fef4792d9182d58fc12f5dd01b40190f941e746752f5d", "f_ba4c6a0d",
            "Pre-existing in an applied migration. Posting-grade validation of 0008: a reversal or a verified year-end opening entry may keep an allocation to a cost centre that was deactivated or became a group after the original posting; new entries still allocate to active leaves only."),
        // Company 0027 (customer groups) replaces two immutability trigger functions of company 0026 (pricing).
        new("0027_company_customer_groups.sql", "ffee736191e102f877198afd24eacd5bcd042068cc92110044dc08ab86b79882", "f_4fab1a41",
            "Pre-existing in an applied migration. The price-list immutability check of 0026 additionally freezes the customer-group column added by 0027."),
        new("0027_company_customer_groups.sql", "ffee736191e102f877198afd24eacd5bcd042068cc92110044dc08ab86b79882", "f_86f87c19",
            "Pre-existing in an applied migration. The immutability check of 0026 additionally freezes the customer-group column added by 0027."),
        // Company 0029 (commercial approval) replaces two trigger functions of company 0028 (commercial documents).
        new("0029_company_commercial_approval.sql", "c389037260353fc31db7f3986ee87cea175b3663e7017bff7e9db8665742b83a", "f_bc72c55d",
            "Pre-existing in an applied migration. The document state guard of 0028 is extended with the approved and rejected states, the official number and the sealed quote of the approval workflow."),
        new("0029_company_commercial_approval.sql", "c389037260353fc31db7f3986ee87cea175b3663e7017bff7e9db8665742b83a", "f_7d3cbe20",
            "Pre-existing in an applied migration. The document event guard of 0028 is extended with the event kinds and transition checks of the approval workflow."),
        // Company 0061 (tracking reassignment, owner decision D-485, OQ-7 option (a)) replaces EXACTLY ONE function of company 0056: the guard function of the tracking entry table. For a stock posting parent the body is the old one; a second parent (a reassignment line) is added.
        new("0061_company_tracking_reassignment.sql", "f491c7aa6a53af8cd1a4a8460a00e00494f67fbd8e59f0e69f2b9c9cb18fd883", "f_b19bfe10",
            "Owner decision D-485 (OQ-7 option (a)), independent security and database-integrity review required: the entry guard of 0056 keeps its posting-parent rules word for word and additionally validates the reassignment parent (document submitted, line exists, item, warehouse, date and quantity taken from the line, direction and lot bound to the line, no expired source lot by its effective expiry, no serial, exactly one parent)."),
        // Company 0085 (cheque forward fix B: re-presentation and outgoing Returned/Stopped, DEFAULT OFF) replaces EXACTLY THREE functions of company 0071 (the cheque register): the transition rule function, the register row guard and the revision consistency function. Owner approval of the exact hash and an independent security review of the three bodies are required (docs/strategy/mig/final/company-tail/cheque-b-design/DESIGN.md).
        new("0085_company_cheque_represent_outgoing_states.sql", "4b80af97a8daccc4c01fddcf29b389b68218db8fc3198a4640e68c946301f72a", "f_de1c4b3e",
            "Cheque forward fix B: the 0071 transition rule function additionally admits the incoming Returned to Portfolio edge (re-presentation, guarded by the per-company setting in the register guard) and the outgoing Portfolio to Returned edge."),
        new("0085_company_cheque_represent_outgoing_states.sql", "4b80af97a8daccc4c01fddcf29b389b68218db8fc3198a4640e68c946301f72a", "f_35a92cd5",
            "Cheque forward fix B: the 0071 register guard is the same body except the final check, which accepts a cycle transition row of this transaction (re-presentation) as the licence of a state change; the setting, the cap and the reason of a re-presentation are checked by the guard of the cycle log (f_1f597df0), not by this function."),
        new("0085_company_cheque_represent_outgoing_states.sql", "4b80af97a8daccc4c01fddcf29b389b68218db8fc3198a4640e68c946301f72a", "f_a2f1151a",
            "Cheque forward fix B: the 0071 revision consistency function counts the rows of both logs (the 0071 log and the cycle log) so a re-presented cheque keeps a contiguous revision."),
    ];
}
