using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// B-4: the cheque print source over the REAL <see cref="ChequeReadService"/>, with the company database opened as the REAL per-company runtime role (role-capable disposable cluster only). Proven: the exact stored decimal is printed,
/// the document is never final, a branch the caller does not hold, a missing permission, a foreign company and an unknown id all give the same null answer (no existence leak). Fixtures are written through the owner connection.
/// </summary>
public class ChequePrintSourcePgTests : CommercialTestBase
{
    protected override bool RolesRequired => true;

    private int holders;

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"cpholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"cprole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        foreach (var code in permissions)
            await Exec($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", ("r", role.Value!.Id), ("p", code));
        await Exec($"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)",
            ("i", Guid.NewGuid()), ("u", user.Id), ("c", Company.Id), ("r", role.Value!.Id), ("k", (short)scope), ("s", (object?)scopeId ?? DBNull.Value), ("e", scope == ScopeKind.Branch ? 1L : DBNull.Value), ("g", Admin.Id));
        return user;
    }

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_cheque_source_prints_the_exact_amount_never_final_and_every_refusal_is_the_same_null()
    {
        await Prepare();
        var b1 = await NewBranchId("CP1"); var b2 = await NewBranchId("CP2"); var party = await NewCustomerId("CPA");
        var reg = new ChequeRegisterService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        var c1 = Ok(await reg.RegisterAsync(Admin.Id, Company.Id, new ChequeInput(ChequeDirection.Incoming, b1, "National Bank", "CP-0001", party, "JOD", 1234.567m, new DateOnly(2026, 1, 1), new DateOnly(2026, 7, 1), "cp-reg-key-0001")));
        var c2 = Ok(await reg.RegisterAsync(Admin.Id, Company.Id, new ChequeInput(ChequeDirection.Outgoing, b2, "Other Bank", "CP-0002", null, "JOD", 5m, new DateOnly(2026, 1, 1), new DateOnly(2026, 7, 2), "cp-reg-key-0002")));
        var all = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Company, null);
        var only1 = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Branch, b1);
        var other = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Company, null);

        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var resolver = RealResolver();
        await using (var conn = await resolver.OpenAsync(Company.Id))
        {
            await using var who = new NpgsqlCommand("SELECT current_user::text", conn);
            Assert.Equal(CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName), (string)(await who.ExecuteScalarAsync())!);
        }
        var source = new ChequePrintSource(new ChequeReadService(Rbac, resolver, Clock));

        var doc = await source.LoadAsync(Company.Id, all.Id, c1.Id, false, default);
        Assert.NotNull(doc);
        Assert.False(doc!.IsFinal);
        Assert.Equal(("cheque", c1.Id, "CP-0001"), (doc.DocumentType, doc.DocumentId, doc.Number));
        Assert.Equal("1,234.567", doc.Render.Scalars["doc.amount"]);
        Assert.Equal(("Incoming", "In portfolio", "JOD", "National Bank"), (doc.Render.Scalars["doc.direction"], doc.Render.Scalars["doc.state"], doc.Render.Scalars["doc.currency"], doc.Render.Scalars["doc.bank"]));
        Assert.Equal(b1.ToString("D"), doc.Render.Scalars["doc.branch"]);
        Assert.Equal(party.ToString("D"), doc.Render.Scalars["doc.party"]);
        Assert.Equal(c2.Id, (await source.LoadAsync(Company.Id, all.Id, c2.Id, true, default))!.DocumentId);
        Assert.Equal("5.00", (await source.LoadAsync(Company.Id, all.Id, c2.Id, true, default))!.Render.Scalars["doc.amount"]);

        // a visible branch works; the hidden branch, a missing permission, a foreign company, an unknown id and the administrator preset all answer null
        Assert.NotNull(await source.LoadAsync(Company.Id, only1.Id, c1.Id, false, default));
        Assert.Null(await source.LoadAsync(Company.Id, only1.Id, c2.Id, false, default));
        Assert.Null(await source.LoadAsync(Company.Id, only1.Id, Guid.NewGuid(), false, default));
        Assert.Null(await source.LoadAsync(Company.Id, other.Id, c1.Id, false, default));
        Assert.Null(await source.LoadAsync(Company.Id, Admin.Id, c1.Id, false, default));
        Assert.Null(await source.LoadAsync(Guid.NewGuid(), all.Id, c1.Id, false, default));
        Assert.Null(await source.LoadAsync(Company.Id, Guid.NewGuid(), c1.Id, false, default));
    }
}
