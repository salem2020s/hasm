using Hasm.Infrastructure.CompanySelection;

namespace Hasm.Infrastructure.Licensing.Gate;

// Q-L42 (D-595 option A): makes the licence write gate honour the customer's STORED company selection. INERT and unwired (D-569): nothing registers or constructs it outside tests.
// The company dimension comes from the published selection snapshot (written by CompanySelectionService after every read and write); the user/seat dimension stays with the seat source it wraps.
// Fail closed: with no snapshot the company lists are unknown, so the source throws and LicenceWriteScopeGate (which catches every exception) refuses the write as `license_read_only`.

public sealed class CompanySelectionGateSource(CompanySelectionSnapshotCache snapshots, IOverLimitSelectionSource seats) : IOverLimitSelectionSource
{
    private CompanySelectionSnapshot Snapshot => snapshots.Current ?? throw new InvalidOperationException("company selection snapshot unavailable");

    public IReadOnlyCollection<Guid> ExistingCompanies() => Snapshot.Existing;
    public IReadOnlyCollection<Guid> WritableCompanies() => Snapshot.Writable;
    public IReadOnlyCollection<Guid> EnabledUsers() => seats.EnabledUsers();
    public IReadOnlyCollection<Guid> SeatedUsers() => seats.SeatedUsers();
}
