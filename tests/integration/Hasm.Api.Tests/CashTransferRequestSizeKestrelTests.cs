namespace Hasm.Api.Tests;

/// <summary>
/// The request-size limits of the cash transfer routes are ENFORCED by the real Kestrel server, not only declared (the lesson of PR 247: a limit is only observable on a route that BINDS a body). The transfer body has no collection, so every
/// route carries the 16 KiB action limit (<c>RequestLimits.Action</c>; <see cref="RequestSizeLimitTests"/> holds the rule for the whole API). One byte over the limit is answered 413 by the routes that bind a body (create, update, cancel);
/// a body exactly at the limit is not refused for its size on any route, the submit route (which binds no body) included.
/// </summary>
public sealed class CashTransferRequestSizeKestrelTests(CashTransferRequestSizeKestrelTests.AdmittedServer admitted) : IClassFixture<CashTransferRequestSizeKestrelTests.AdmittedServer>
{
    public sealed class AdmittedServer : IDisposable
    {
        internal RealKestrelHost Host { get; } = new(admitEveryone: true);
        public void Dispose() => Host.Dispose();
    }

    private readonly RealKestrelHost server = admitted.Host;
    private const string Root = "/api/v1/company/cash-transfers";
    private const int Action = 16 * 1024;

    /// <summary>Every body-accepting transfer route with its method and its limit (the route list is pinned by <c>CashTransferUnitTests</c>).</summary>
    public static TheoryData<string, string, int> Routes => new()
    {
        { "POST", Root, Action },
        { "PUT", Root + "/{0}", Action },
        { "POST", Root + "/{0}/submit", Action },
        { "POST", Root + "/{0}/cancel", Action },
    };

    /// <summary>The routes that BIND a request body: Kestrel enforces a limit only when the body is read, so the submit route (a state transition that binds no body) never answers 413 and is covered by the at-limit test only.</summary>
    public static TheoryData<string, string, int> BodyBindingRoutes => new()
    {
        { "POST", Root, Action },
        { "PUT", Root + "/{0}", Action },
        { "POST", Root + "/{0}/cancel", Action },
    };

    private static string Path(string route) => string.Format(route, Guid.NewGuid());

    private static string Body(int bytes)
    {
        const string prefix = "{\"note\":\"", suffix = "\"}";
        return prefix + new string('x', bytes - prefix.Length - suffix.Length) + suffix;
    }

    [Theory, MemberData(nameof(BodyBindingRoutes))]
    public async Task One_byte_over_the_limit_of_a_transfer_route_that_binds_a_body_is_refused_413_by_Kestrel(string method, string route, int limit)
    {
        Assert.Equal(413, await server.PostStatus(Path(route), Body(limit + 1), method: method));
        Assert.Equal(413, await server.PostStatus(Path(route), Body(limit + 1), chunked: true, method: method));
    }

    [Theory, MemberData(nameof(Routes))]
    public async Task A_body_exactly_at_the_limit_of_a_transfer_route_is_not_refused_for_its_size(string method, string route, int limit) =>
        Assert.NotEqual(413, await server.PostStatus(Path(route), Body(limit), method: method));
}
