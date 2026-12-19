using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashPostingReview;

namespace Hasm.TestSupport.D214;

/// <summary>The D-214 gates that have a test-only opening. Deliberately an exclusive enum (no flags, no "All"): a test opens ONE gate by its explicit name.</summary>
public enum D214Gate
{
    /// <summary>Cash and bank posting (D-214): both independent review rows recorded in the company database; opened by <see cref="D214TestComposition.OpenCashPostingAsync"/>.</summary>
    CashPosting = 1,
    /// <summary>COGS clearing composition flag (S4d3-5): opened by <see cref="D214TestComposition.OpenCogsClearing"/>, an options value handed to a test-constructed service or test host.</summary>
    CommercialCogsClearing = 2,
    /// <summary>Supplier invoice rounding tolerance (S6 option B, D-472): opened by <see cref="D214TestComposition.OpenRoundingTolerance"/>, an options value passed to <c>SupplierInvoiceMatcher.Match</c> by the test.</summary>
    InvoiceRoundingTolerance = 3,
}

/// <summary>
/// CU-6 / D-644: the supported TEST-ONLY composition of the D-214 posting gates. It opens a gate ONLY inside a disposable composition (a loopback PostgreSQL on the isolated test port 5433, or an options value passed to a
/// service a test constructs itself). It changes no production code or behaviour, is not referenced by src/ or Program.cs, and is never evidence that a gate may be opened in production: the independent accounting and security
/// reviews bound to the exact head and the owner's per-gate instruction (DP-11, Q-ACC-001) are NOT given by this helper. See docs/local-worker/D214-TEST-COMPOSITION.md.
/// </summary>
public static class D214TestComposition
{
    /// <summary>The only port a gate may be opened on (the isolated test cluster).</summary>
    public const int DisposableClusterPort = 5433;

    /// <summary>The gates that exist in code but have NO test-only opening here (a compile-time constant or a per-call input of src/, not an injectable composition value); listed so nobody assumes they are covered.</summary>
    public static IReadOnlyList<string> GatesWithoutTestOpening { get; } =
        ["CommercialEffectJudgeInput.ReconciliationEnabled (per-call input of the revenue effect)"];

    /// <summary>Throws unless the connection targets a loopback host on the isolated test port 5433 (never 5432, never a remote host).</summary>
    public static void RequireDisposableCluster(NpgsqlConnection conn)
    {
        ArgumentNullException.ThrowIfNull(conn);
        var b = new NpgsqlConnectionStringBuilder(conn.ConnectionString);
        var hosts = (b.Host ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var loopback = hosts.Length > 0 && hosts.All(h => h is "127.0.0.1" or "localhost" or "::1");
        if (!loopback || b.Port != DisposableClusterPort)
            throw new InvalidOperationException($"D-214 test composition refuses a connection that is not loopback:{DisposableClusterPort} (the isolated disposable cluster).");
    }

    /// <summary>Opens the cash posting gate by recording BOTH review rows. Needs the OWNER connection of a disposable cluster (the runtime role cannot write the rows). Idempotence is not offered: opening twice fails on the primary key.</summary>
    public static async Task OpenCashPostingAsync(NpgsqlConnection ownerConnection, CancellationToken ct = default)
    {
        RequireDisposableCluster(ownerConnection);
        if (ownerConnection.State != System.Data.ConnectionState.Open) await ownerConnection.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            $"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (1, 'test-only/d214-accounting', 'test-composition', now()), (2, 'test-only/d214-security', 'test-composition', now())", ownerConnection);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>A COGS clearing options value with the flag ON, for a test-constructed service. It never mutates <see cref="CommercialClearingOptions.Production"/>.</summary>
    public static CommercialClearingOptions OpenCogsClearing() => new(ClearingEnabled: true);

    /// <summary>A rounding tolerance options value that is ON (at most one base minor unit per line), for a test calling <c>SupplierInvoiceMatcher.Match</c>. The constant <c>InvoiceRoundingTolerance.Enabled</c> stays false.</summary>
    public static InvoiceRoundingToleranceOptions OpenRoundingTolerance() => new(Enabled: true);
}
