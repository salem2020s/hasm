using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.PrintTemplates;
using Npgsql;
using Ps = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateSeal;
using Pa = Hasm.Infrastructure.SystemDatabase.SystemSchema;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M12 intake, review L-2 of docs/review-records/lw-m12-integration-review.md (H-1 of the earlier review): printing a cash voucher needs <c>company.cashvouchers.view</c> ON THE VOUCHER'S BRANCH in addition to
/// <c>company.printtemplates.print</c>. Over the real application (the production composition wires the print API): a voucher of another branch is answered like a missing document (404), nothing is sealed and nothing is
/// audited, while a company-wide viewer reaches the voucher (a draft is refused as not final, which proves the voucher exists).
/// </summary>
public class PrintVoucherBranchAuthorizationTests : CashVoucherTestBase
{
    private async Task AlsoHold(Guid userId, string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, "printrole" + Guid.NewGuid().ToString("N")[..8], [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {Pa.RolePermission.Table} ({Pa.RolePermission.RoleId}, {Pa.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {Pa.RoleAssignment.Table} ({Pa.RoleAssignment.Id}, {Pa.RoleAssignment.UserId}, {Pa.RoleAssignment.CompanyId}, {Pa.RoleAssignment.RoleId}, {Pa.RoleAssignment.ScopeKind}, {Pa.RoleAssignment.ScopeId}, " +
            $"{Pa.RoleAssignment.ScopeEpoch}, {Pa.RoleAssignment.GrantedAtUtc}, {Pa.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", userId); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
    }

    [PostgresFact]
    public async Task A_voucher_of_another_branch_is_answered_404_to_a_branch_scoped_viewer_and_nothing_is_sealed_or_audited()
    {
        await StartV();
        var main = await MainBranch();
        var second = (await Domain.CreateAsync(Admin.Id, Company.Id, new BranchInput("B2", "فرع", "Second", null, null, null, null, null, null, null, null))).Value!.Id;
        var box = await Box("c2", second, "1102"); var sales = await Gl("4101", 4);
        var clerk = await AsMember(Clerk);
        var id = IdOf(await Post(clerk, Body("receipt", box, "k-print-branch-0001", Line(sales, 10m))));
        var url = $"/api/v1/company/print/documents/cash_voucher/{id}/print";

        // the viewer holds the voucher view only on the MAIN branch and the print permission company-wide
        var branchViewer = await Holder([PermissionCatalog.Codes.CashVouchersView], ScopeKind.Branch, main);
        await AlsoHold(branchViewer.Id, ["company.printtemplates.print"], ScopeKind.Company, null);
        var denied = await Send(HttpMethod.Post, url, null, await SignIn(branchViewer));
        Assert.Equal((HttpStatusCode.NotFound, "print_document_not_found"), (denied.Status, denied.Error));

        // a company-wide viewer reaches the same voucher: the draft is refused as NOT FINAL (it exists), which makes the 404 above a branch refusal
        var companyViewer = await Holder([PermissionCatalog.Codes.CashVouchersView, "company.printtemplates.print"], ScopeKind.Company, null);
        var reached = await Send(HttpMethod.Post, url, null, await SignIn(companyViewer));
        Assert.Equal((HttpStatusCode.Conflict, "print_document_not_final"), (reached.Status, reached.Error));

        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
        Assert.Equal(0L, await Events(PrintTemplateAuditEvents.DocumentPrinted));
    }
}
