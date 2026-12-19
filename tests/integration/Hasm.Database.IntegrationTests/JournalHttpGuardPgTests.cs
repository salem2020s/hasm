using System.Net;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// QA-S03 / QA-037 (Preview 17): the journal HTTP contract for the two refusals the service tests already pin (JournalTests): an unbalanced entry is never submitted or posted
/// (<c>entry_not_balanced</c>) and an entry is reversed at most once (<c>already_reversed</c>), both seen through the real API with the original left unchanged.
/// </summary>
public class JournalHttpGuardPgTests : JournalTestBase
{
    [PostgresFact]
    public async Task QA_S03_over_HTTP_an_unbalanced_draft_is_saved_but_submit_is_refused_with_entry_not_balanced_and_the_draft_is_unchanged()
    {
        await StartApi();
        BuildChartFacade();
        BuildJournalFacade();
        await PrepareJournalForApi();
        const string Base = "/api/v1/company/journal";
        var cookie = await SignIn(Admin);
        var unbalanced = new { entryDate = "2026-03-10", description = "unbalanced", branchId = Main, lines = new object[]
        {
            new { accountId = Cash.Id, debit = 100m },
            new { accountId = Sales.Id, credit = 90m },
        } };
        var created = await Send(HttpMethod.Post, Base, unbalanced, cookie);
        Assert.Equal(HttpStatusCode.Created, created.Status);             // a draft may be unbalanced (approved behaviour)
        Assert.False(created.Json.GetProperty("balanced").GetBoolean());
        var id = created.Json.GetProperty("entry").GetProperty("id").GetGuid();
        var submit = await Send(HttpMethod.Post, $"{Base}/{id}/submit", null, cookie, ifMatch: "\"1\"");
        Assert.Equal(HttpStatusCode.Conflict, submit.Status);
        Assert.Equal("entry_not_balanced", submit.Json.GetProperty("error").GetString());
        var post = await Send(HttpMethod.Post, $"{Base}/{id}/post", null, cookie, ifMatch: "\"1\"");
        Assert.NotEqual(HttpStatusCode.OK, post.Status);                  // never posted either
        var after = await Send(HttpMethod.Get, $"{Base}/{id}", cookie: cookie);
        Assert.Equal("draft", after.Json.GetProperty("entry").GetProperty("status").GetString());
        Assert.Equal("\"1\"", Etag(after));                             // revision unchanged: nothing was written
    }

    [PostgresFact]
    public async Task QA_037_over_HTTP_a_second_reversal_is_refused_with_already_reversed_and_the_original_is_unchanged()
    {
        await StartApi();
        BuildChartFacade();
        BuildJournalFacade();
        await PrepareJournalForApi();
        const string Base = "/api/v1/company/journal";
        var cookie = await SignIn(Admin);
        var body = new { entryDate = "2026-03-10", description = "to reverse", branchId = Main, lines = new object[]
        {
            new { accountId = Cash.Id, debit = 250m },
            new { accountId = Sales.Id, credit = 250m },
        } };
        var created = await Send(HttpMethod.Post, Base, body, cookie);
        var id = created.Json.GetProperty("entry").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, $"{Base}/{id}/submit", null, cookie, ifMatch: "\"1\"")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, $"{Base}/{id}/post", null, cookie, ifMatch: "\"1\"")).Status);
        var before = await Send(HttpMethod.Get, $"{Base}/{id}", cookie: cookie);
        var first = await Send(HttpMethod.Post, $"{Base}/{id}/reverse", new { entryDate = "2026-04-02" }, cookie, ifMatch: Etag(before));
        Assert.Equal(HttpStatusCode.OK, first.Status);
        var between = await Send(HttpMethod.Get, $"{Base}/{id}", cookie: cookie);
        var second = await Send(HttpMethod.Post, $"{Base}/{id}/reverse", new { entryDate = "2026-04-03" }, cookie, ifMatch: Etag(between));
        Assert.Equal(HttpStatusCode.Conflict, second.Status);
        Assert.Equal("already_reversed", second.Json.GetProperty("error").GetString());
        var after = await Send(HttpMethod.Get, $"{Base}/{id}", cookie: cookie);
        Assert.Equal(between.Json.GetProperty("entry").GetProperty("status").GetString(), after.Json.GetProperty("entry").GetProperty("status").GetString());
        Assert.Equal(Etag(between), Etag(after));
        Assert.Equal(between.Json.GetProperty("lines").GetRawText(), after.Json.GetProperty("lines").GetRawText());
        Assert.Equal(between.Json.GetProperty("baseDebitTotal").GetString(), after.Json.GetProperty("baseDebitTotal").GetString());
        // exactly one reversal exists for the original
        var list = await Send(HttpMethod.Get, $"{Base}?status=all", cookie: cookie);
        var reversals = list.Json.GetProperty("entries").EnumerateArray().Count(e => e.GetProperty("type").GetString() == "reversal");
        Assert.Equal(1, reversals);
    }

    /// <summary>The base preparation, reusing the API host that StartApi already created.</summary>
    private async Task PrepareJournalForApi()
    {
        BuildJournalFacade();
        Ok(await Svc.PutSettingsAsync(Admin.Id, Company.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "UTC")));
        foreach (var (code, isBase, enabled) in new[] { ("JOD", true, true), ("USD", false, true) })
            await InCompany(Company.PhysicalDatabaseName, $"INSERT INTO {CompanySchema.CompanyCurrency.Table} ({CompanySchema.CompanyCurrency.Code}, {CompanySchema.CompanyCurrency.IsBase}, {CompanySchema.CompanyCurrency.Enabled}, {CompanySchema.CompanyCurrency.Revision}, {CompanySchema.CompanyCurrency.UpdatedAtUtc}) VALUES ('{code}', {(isBase ? "true" : "false")}, {(enabled ? "true" : "false")}, 1, now())");
        Year = Ok(await Cal.CreateYearAsync(Admin.Id, Company.Id, new FiscalYearInput("FY2026", new DateOnly(2026, 1, 1), "monthly")));
        Cash = await NewAccount("1101", "asset"); Sales = await NewAccount("4101", "revenue"); Rounding = await NewAccount("5206", "expense", policy: "any");
        Main = await MainBranch();
    }
}
