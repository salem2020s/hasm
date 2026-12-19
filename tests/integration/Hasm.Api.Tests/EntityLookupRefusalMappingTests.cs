using System.Text;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Lookup;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>
/// N-4b (review M-1): the REAL kinds, run through the real <see cref="EntityLookupService"/> (fake permission and store adapters, no database) and the very result mapper the live routes use
/// (<c>CompanyConfigurationEndpoints.Map</c>), executed into an HTTP response: every refusal is exactly <c>403 {"error":"forbidden"}</c>, byte-identical for every cause, and the store is never consulted.
/// A refusal changed to 404 or to a kind-specific code (for example <c>unknown_kind</c>) fails here. Over a real database the same paths are covered by the PostgreSQL read matrix.
/// </summary>
public class EntityLookupRefusalMappingTests
{
    private static readonly Guid Co = Guid.Parse("c0000000-0000-0000-0000-000000000001"), OtherCo = Guid.Parse("c0000000-0000-0000-0000-000000000002"), User = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid Br = Guid.Parse("b0000000-0000-0000-0000-00000000000a");

    private sealed class Perms(EffectivePermissions eff) : IEntityLookupPermissions
    {
        public Task<EffectivePermissions> GetAsync(Guid userId, Guid companyId, CancellationToken ct) => Task.FromResult(eff);
    }

    private sealed class Store : IEntityLookupStore
    {
        public int Calls, Queries;
        public Task<IReadOnlyList<LookupRow>> QueryAsync(Guid companyId, LookupQuery q, CancellationToken ct) { Calls++; Queries++; return Task.FromResult<IReadOnlyList<LookupRow>>([]); }
        public Task<bool> BranchExistsAsync(Guid companyId, Guid branchId, CancellationToken ct) { Calls++; return Task.FromResult(false); }
    }

    private static readonly string[] Kinds = ["bankAccount", "bankSession", "party", "branch", "warehouse", "item", "itemGroup", "account", "costCenter", "fiscalYear", "document"];

    private static async Task<(int Status, string Body, string? Cache)> Run(IResult result)
    {
        var ctx = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        ctx.Response.Body = new MemoryStream();
        await result.ExecuteAsync(ctx);
        ctx.Response.Body.Position = 0;
        return (ctx.Response.StatusCode, Encoding.UTF8.GetString(((MemoryStream)ctx.Response.Body).ToArray()), null);
    }

    private static (EntityLookupService Svc, Store Store) Make(params string[] codes)
    {
        var grants = codes.Length == 0 ? [] : new[] { new GrantedRole(Guid.NewGuid(), Guid.NewGuid(), ScopeKind.Company, null, new HashSet<string>(codes)) };
        var store = new Store();
        return (new EntityLookupService(new Perms(new EffectivePermissions(PermissionCatalog.Default, grants)), store), store);
    }

    private static async Task<(int Status, string Body)> Search(EntityLookupService svc, string kind, string? scope = null, string? text = "a")
    {
        var r = await svc.SearchAsync(User, Co, new EntityLookupRequest(kind, text, null, null, scope, null));
        var (st, body, _) = await Run(CompanyConfigurationEndpoints.Map(r, p => new { items = p.Items.Select(o => new { id = o.Id, label = o.Label }).ToList(), nextCursor = p.NextCursor, scope = p.Scope }));
        return (st, body);
    }

    private static async Task<(int Status, string Body)> Labels(EntityLookupService svc, string kind, string? scope = null)
    {
        var r = await svc.LabelsAsync(User, Co, kind, [Guid.NewGuid()], null, scope);
        var (st, body, _) = await Run(CompanyConfigurationEndpoints.Map(r, l => new { labels = l.Select(p => new { id = p.Key, label = p.Value }).ToList() }));
        return (st, body);
    }

    private const string Forbidden = "{\"error\":\"forbidden\"}";

    [Fact]
    public async Task A_member_without_any_permission_gets_exactly_403_forbidden_for_every_real_kind_on_both_routes_and_the_store_is_never_read()
    {
        var (svc, store) = Make();
        foreach (var kind in Kinds)
        {
            Assert.Equal((403, Forbidden), await Search(svc, kind));
            Assert.Equal((403, Forbidden), await Labels(svc, kind));
        }
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task Every_other_refusal_cause_is_the_same_bytes_as_the_no_permission_refusal()
    {
        var (svc, store) = Make(PermissionCatalog.Codes.ItemsView);
        var foreign = EntityLookupService.FormatScope(OtherCo, null);
        var branch = EntityLookupService.FormatScope(Co, Br);
        (string Kind, string? Scope)[] causes =
        [
            ("party", null),                  // real kind, permission not held
            ("not-a-kind", null), ("Item", null), ("", null), ("recurringTemplate", null),   // unknown, wrong case, empty, unsupported
            ("item", foreign),                // foreign company scope
            ("item", "garbage"),              // malformed scope
            ("branch", branch),               // branch scope on a kind the caller holds no grant for
        ];
        foreach (var (kind, scope) in causes)
        {
            Assert.Equal((403, Forbidden), await Search(svc, kind, scope));
            Assert.Equal((403, Forbidden), await Labels(svc, kind, scope));
            // the only cause that may ask the store is a branch scope of a company-wide holder (the branch existence check, answered with the same bytes); no rows are ever queried
            Assert.True(store.Queries == 0, $"{kind}/{scope} queried rows");
        }
        // a holder of the permission is NOT refused (the 403 above is not a blanket answer)
        Assert.Equal(200, (await Search(svc, "item")).Status);
    }
}
