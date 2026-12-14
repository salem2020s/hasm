using System.Reflection;
using Xunit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// A test that makes the PRODUCT create databases whose names do not carry the disposable prefix (the update copies and retained databases, <c>hupdc...</c> / <c>hupdx...</c>) must run ALONE:
/// every PostgreSQL test class gates on the server's database inventory (<see cref="PostgresClusterIdentity"/>), which refuses while ANY non-prefixed database exists, so a concurrently
/// running class of the same process would fail with "The server holds databases that are not disposable test databases" (hosted CI, main run 49255588240, shard 3). The gate is not relaxed:
/// the class runs in a collection with parallelization disabled (xUnit runs such collections after the parallel ones, one at a time).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NonPrefixedDatabaseCollection
{
    public const string Name = "Non-prefixed databases (serial)";
}
