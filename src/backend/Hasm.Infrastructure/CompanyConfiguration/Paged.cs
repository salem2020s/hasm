namespace Hasm.Infrastructure.CompanyConfiguration;

/// <summary>
/// The shared page-response contract (PAGINATION-1, slice 4a-1): <c>items</c>, the <c>total</c> of rows matching the (permission-scoped) filter, and the <c>offset</c> and <c>limit</c> that were applied.
/// New list endpoints return it; existing list responses keep their own property names and only ADD <c>offset</c> and <c>limit</c> (never renamed).
/// </summary>
public sealed record Paged<T>(IReadOnlyList<T> Items, long Total, int Offset, int Limit);
