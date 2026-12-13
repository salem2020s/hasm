using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.SystemDatabase;

// Owner decision D-485 (2026-12-08, OQ-7 option (a)). Changing this file is a SAFEGUARD CHANGE: see docs/MIGRATION-GUARD.md ("Narrow allow path for NOT NULL") and docs/DEVELOPMENT.md, "Migration guard".
public static partial class MigrationGuard
{
    /// <summary>
    /// SAFEGUARD-CHANGE ALLOWLIST. A migration may contain the statement "ALTER TABLE t ALTER COLUMN c DROP NOT NULL" (the ONLY form of DROP the guard ever lets through) ONLY when the migration (name AND checksum), the table and the column are listed here.
    /// There is no general exception: any other DROP, any other form of the statement, any other column, table, migration or content is refused. The two entries below are the two parent columns (the stock posting id and the stock posting line number) of the tracking
    /// entry table created by migration 0056, relaxed by migration 0061 so that a tracking entry can have a reassignment line as its other parent; a CHECK constraint of 0061 keeps exactly one parent. Adding an entry needs an explicit owner approval, independent security and
    /// database-integrity reviews and a catalog test, and extends the pinned list in MigrationGuardTests in the same reviewed change.
    /// </summary>
    public static IReadOnlyList<GuardNotNullDrop> ApprovedNotNullDrops { get; } =
    [
        new(MigrationSet.Company, 61, "0061_company_tracking_reassignment.sql", "f491c7aa6a53af8cd1a4a8460a00e00494f67fbd8e59f0e69f2b9c9cb18fd883", CompanySchema.ItemTrackingEntry.Table, CompanySchema.ItemTrackingEntry.PostingId,
            "Owner decision D-485 (OQ-7 option (a)): the posting id of a tracking entry may be null, because the entry of a tracking reassignment has a reassignment line as its parent instead; exactly one parent is enforced by constraint and guard."),
        new(MigrationSet.Company, 61, "0061_company_tracking_reassignment.sql", "f491c7aa6a53af8cd1a4a8460a00e00494f67fbd8e59f0e69f2b9c9cb18fd883", CompanySchema.ItemTrackingEntry.Table, CompanySchema.ItemTrackingEntry.PostingLineNo,
            "Owner decision D-485 (OQ-7 option (a)): the posting line number of a tracking entry may be null for the same reason; both posting columns are set or both are null by constraint."),
    ];
}
