using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Preferences;
using Npgsql;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;
using P = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserPreference;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Per-user preferences (P1 backend, D-297; system migration 0043) against a real disposable PostgreSQL system database: strict isolation between users, the key registry and per-key validation, scope and company access,
/// optimistic concurrency per row, persistence across a new service instance (a restart), the per-user row cap and the shape guards of the table itself.
/// </summary>
public class UserPreferenceTests : AccessTestBase
{
    private UserPreferenceService Svc = null!;

    private async Task StartPrefs()
    {
        await StartAccess();
        Svc = NewService();
    }

    private UserPreferenceService NewService() => new(Options.BuildSystemConnectionString(admin: true), Clock);

    public override async Task DisposeAsync()
    {
        if (Svc is not null) await Svc.DisposeAsync();
        await base.DisposeAsync();
    }

    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement.Clone();
    private const string Cols = """{"visible":["code","name"],"order":["name","code"],"widths":{"code":120}}""";

    [PostgresFact]
    public async Task A_preference_is_created_read_replaced_listed_and_deleted_with_a_revision_per_row()
    {
        await StartPrefs();
        var u = await NewPerson();
        var created = Ok(await Svc.PutAsync(u.Id, "language", null, null, 0, J("\"ar\"")));
        Assert.Equal((1L, "language", (Guid?)null, ""), (created.Revision, created.Key, created.CompanyId, created.Screen));
        Assert.Equal("ar", created.Value.GetString());
        var replaced = Ok(await Svc.PutAsync(u.Id, "language", null, null, 1, J("\"en\"")));
        Assert.Equal(2L, replaced.Revision);
        Assert.Equal("en", Ok(await Svc.GetAsync(u.Id, "language", null, null)).Value.GetString());
        Ok(await Svc.PutAsync(u.Id, "focusMode", null, null, 0, J("true")));
        Ok(await Svc.PutAsync(u.Id, "statusBar", null, null, 0, J("""{"visible":false}""")));
        Ok(await Svc.PutAsync(u.Id, "columns", null, "items.list", 0, J(Cols)));
        var all = Ok(await Svc.ListAsync(u.Id, new PreferenceFilter(null, null, false)));
        Assert.Equal(["columns", "focusMode", "language", "statusBar"], all.Select(p => p.Key));
        Assert.Equal(["focusMode", "language", "statusBar"], Ok(await Svc.ListAsync(u.Id, new PreferenceFilter(null, null, true))).Select(p => p.Key));
        Assert.Equal(["columns"], Ok(await Svc.ListAsync(u.Id, new PreferenceFilter(null, "items.list", false))).Select(p => p.Key));
        Ok(await Svc.DeleteAsync(u.Id, "language", null, null, 2));
        Fails(await Svc.GetAsync(u.Id, "language", null, null), AccessStatus.NotFound, "not_found");
    }

    [PostgresFact]
    public async Task Preferences_persist_for_a_new_service_instance_and_across_sessions()
    {
        await StartPrefs();
        var u = await NewPerson();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var m = await NewMember(company, admin);
        Ok(await Svc.PutAsync(m.Id, "filters", company, "items.list", 0, J("""{"values":{"state":"active","min":5,"onlyMine":true,"none":null},"sortBy":"code","sortDir":"desc"}""")));
        await Svc.DisposeAsync();
        Svc = NewService();                                                                                          // a restart: a new data source, nothing cached
        var again = Ok(await Svc.GetAsync(m.Id, "filters", company, "items.list"));
        Assert.Equal(1L, again.Revision);
        Assert.Equal("desc", again.Value.GetProperty("sortDir").GetString());
        Assert.Empty(Ok(await Svc.ListAsync(u.Id, new PreferenceFilter(null, null, false))));
    }

    [PostgresFact]
    public async Task One_user_can_never_read_or_change_another_users_preferences()
    {
        await StartPrefs();
        var a = await NewPerson("alice");
        var b = await NewPerson("bobby");
        Ok(await Svc.PutAsync(a.Id, "language", null, null, 0, J("\"ar\"")));
        Ok(await Svc.PutAsync(a.Id, "columns", null, "items.list", 0, J(Cols)));
        Assert.Empty(Ok(await Svc.ListAsync(b.Id, new PreferenceFilter(null, null, false))));
        Fails(await Svc.GetAsync(b.Id, "language", null, null), AccessStatus.NotFound);
        Fails(await Svc.DeleteAsync(b.Id, "language", null, null, 1), AccessStatus.NotFound);                       // B cannot delete A's row, not even with A's revision
        Assert.Equal(0, Ok(await Svc.ResetAsync(b.Id, new PreferenceFilter(null, null, true))));
        Assert.Equal(0, Ok(await Svc.ResetAsync(b.Id, new PreferenceFilter(null, "items.list", false))));
        // B writes the same key as a NEW row of its own (revision 0 expected: A's row is invisible to B), A's row is untouched
        var bRow = Ok(await Svc.PutAsync(b.Id, "language", null, null, 0, J("\"en\"")));
        Assert.Equal(1L, bRow.Revision);
        var aRow = Ok(await Svc.GetAsync(a.Id, "language", null, null));
        Assert.Equal(("ar", 1L), (aRow.Value.GetString(), aRow.Revision));
        Assert.Equal(2L, await Scalar<long>($"SELECT count(*) FROM {P.Table} WHERE {P.PrefKey} = 'language'"));
        Assert.Equal(1, Ok(await Svc.ResetAsync(a.Id, new PreferenceFilter(null, "items.list", false))));
        Assert.Equal("en", Ok(await Svc.GetAsync(b.Id, "language", null, null)).Value.GetString());
    }

    [PostgresFact]
    public async Task Unknown_keys_bad_scopes_and_bad_values_are_refused_and_store_nothing()
    {
        await StartPrefs();
        var u = await NewPerson();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var m = await NewMember(company, admin);
        var longText = new string('x', 65);
        (string Key, Guid? Company, string? Screen, string Json, string Code)[] cases =
        [
            ("nope", null, null, "true", "unknown_key"), (null!, null, null, "true", "unknown_key"), ("Language", null, null, "\"ar\"", "unknown_key"), ("../x", null, null, "1", "unknown_key"),
            ("language", null, "items.list", "\"ar\"", "invalid_scope"),                        // global-only key with a screen
            ("language", company, null, "\"ar\"", "invalid_scope"),                             // global-only key with a company
            ("columns", null, null, "{}", "invalid_scope"),                                     // screen required
            ("columns", null, "Bad Screen", "{}", "invalid_scope"), ("columns", null, "ok.screen", "{}", "ok"),
            ("favorites", null, "items.list", """{"items":[]}""", "invalid_scope"),             // no screen allowed
            ("columns", Guid.Empty, "items.list", "{}", "invalid_scope"),
            ("language", null, null, "\"fr\"", "invalid_value"), ("language", null, null, "1", "invalid_value"), ("language", null, null, "null", "invalid_value"),
            ("language", null, null, "\"aaaaaaaaaaaaaaaaaaaaaaaa\"", "value_too_large"),
            ("focusMode", null, null, "\"true\"", "invalid_value"), ("focusMode", null, null, "[]", "invalid_value"),
            ("statusBar", null, null, """{"visible":true,"extra":1}""", "invalid_value"), ("statusBar", null, null, "{}", "invalid_value"), ("statusBar", null, null, """{"visible":true,"visible":false}""", "invalid_value"),
            ("columns", null, "items.list", """{"visible":["a","a"]}""", "invalid_value"),     // duplicates
            ("columns", null, "items.list", """{"visible":["a b"]}""", "invalid_value"),       // not an identifier
            ("columns", null, "items.list", """{"widths":{"a":5}}""", "invalid_value"),        // below the minimum width
            ("columns", null, "items.list", """{"widths":{"a":120.5}}""", "invalid_value"),    // not an integer
            ("columns", null, "items.list", """{"note":"remember to call Ahmed"}""", "invalid_value"),   // no free-text members
            ("filters", null, "items.list", "{\"values\":{\"q\":\"" + longText + "\"}}", "invalid_value"),
            ("filters", null, "items.list", """{"values":{"q":{"nested":1}}}""", "invalid_value"),
            ("filters", null, "items.list", "{\"values\":{\"q\":\"line\\nbreak\"}}", "invalid_value"),
            ("favorites", null, null, """{"items":[{"kind":"item","id":"has space"}]}""", "invalid_value"),
            ("widgets", null, null, """{"items":[{"id":"w1","visible":true,"order":1000}]}""", "invalid_value"),
        ];
        foreach (var (key, c, screen, json, code) in cases)
        {
            var who = c is { } cc && cc != Guid.Empty ? m.Id : u.Id;
            var r = await Svc.PutAsync(who, key, c, screen, 0, J(json));
            if (code == "ok") { Ok(r); continue; }
            Assert.True(r.Status == AccessStatus.Invalid && r.Code == code, $"{key} {screen} {json}: {r.Status} {r.Code}");
        }
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {P.Table}"));                                     // only the one valid case
        Assert.Equal(["columns"], Ok(await Svc.ListAsync(u.Id, new PreferenceFilter(null, "ok.screen", false))).Select(p => p.Key));
        Fails(await Svc.ListAsync(u.Id, new PreferenceFilter(Guid.Empty, null, false)), AccessStatus.Invalid, "invalid_scope");
        Fails(await Svc.ListAsync(u.Id, new PreferenceFilter(company, null, true)), AccessStatus.Invalid, "invalid_scope");
        Fails(await Svc.ListAsync(u.Id, new PreferenceFilter(null, "Bad Screen", false)), AccessStatus.Invalid, "invalid_scope");
        Fails(await Svc.ResetAsync(u.Id, new PreferenceFilter(null, null, false)), AccessStatus.Invalid, "invalid_scope");   // wiping everything needs an explicit scope
    }

    [PostgresFact]
    public async Task A_company_scoped_preference_needs_active_membership_and_is_hidden_when_it_ends()
    {
        await StartPrefs();
        var company = await NewCompany();
        var other = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var outsider = await NewPerson("outsider");
        Ok(await Svc.PutAsync(member.Id, "favorites", company, null, 0, J("""{"items":[{"kind":"item","id":"42"}]}""")));
        Ok(await Svc.PutAsync(member.Id, "language", null, null, 0, J("\"ar\"")));
        Fails(await Svc.PutAsync(outsider.Id, "favorites", company, null, 0, J("""{"items":[]}""")), AccessStatus.Forbidden, "forbidden");
        Fails(await Svc.GetAsync(outsider.Id, "favorites", company, null), AccessStatus.Forbidden);
        Fails(await Svc.ListAsync(outsider.Id, new PreferenceFilter(company, null, false)), AccessStatus.Forbidden);
        Fails(await Svc.DeleteAsync(outsider.Id, "favorites", company, null, 1), AccessStatus.Forbidden);
        Fails(await Svc.ResetAsync(outsider.Id, new PreferenceFilter(company, null, false)), AccessStatus.Forbidden);
        Fails(await Svc.PutAsync(member.Id, "favorites", other, null, 0, J("""{"items":[]}""")), AccessStatus.Forbidden);   // a member of ANOTHER company only
        Fails(await Svc.PutAsync(member.Id, "favorites", Guid.NewGuid(), null, 0, J("""{"items":[]}""")), AccessStatus.Forbidden);   // an unknown company is indistinguishable
        Assert.Equal(2, Ok(await Svc.ListAsync(member.Id, new PreferenceFilter(null, null, false))).Count);
        await Exec($"UPDATE {M.Table} SET {M.RevokedAtUtc} = now() WHERE {M.UserId} = @u AND {M.CompanyId} = @c", ("u", member.Id), ("c", company));
        Fails(await Svc.GetAsync(member.Id, "favorites", company, null), AccessStatus.Forbidden);
        Fails(await Svc.PutAsync(member.Id, "favorites", company, null, 1, J("""{"items":[]}""")), AccessStatus.Forbidden);
        Assert.Equal(["language"], Ok(await Svc.ListAsync(member.Id, new PreferenceFilter(null, null, false))).Select(p => p.Key));   // the row stays but is not served
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {P.Table} WHERE {P.CompanyId} = @c", ("c", company)));
    }

    [PostgresFact]
    public async Task Revisions_are_checked_per_row_and_a_stale_or_missing_precondition_changes_nothing()
    {
        await StartPrefs();
        var u = await NewPerson();
        Fails(await Svc.PutAsync(u.Id, "language", null, null, null, J("\"ar\"")), AccessStatus.PreconditionRequired);
        Fails(await Svc.DeleteAsync(u.Id, "language", null, null, null), AccessStatus.PreconditionRequired);
        Assert.Equal(0L, Stale(await Svc.PutAsync(u.Id, "language", null, null, 3, J("\"ar\""))));                    // no row: current revision 0
        Ok(await Svc.PutAsync(u.Id, "language", null, null, 0, J("\"ar\"")));
        Assert.Equal(1L, Stale(await Svc.PutAsync(u.Id, "language", null, null, 0, J("\"en\""))));                    // creating over an existing row
        Ok(await Svc.PutAsync(u.Id, "language", null, null, 1, J("\"en\"")));
        Assert.Equal(2L, Stale(await Svc.PutAsync(u.Id, "language", null, null, 1, J("\"ar\""))));                    // a stale writer
        Assert.Equal(2L, Stale(await Svc.DeleteAsync(u.Id, "language", null, null, 1)));
        Assert.Equal("en", Ok(await Svc.GetAsync(u.Id, "language", null, null)).Value.GetString());
        Ok(await Svc.PutAsync(u.Id, "focusMode", null, null, 0, J("false")));                                          // another key has its own revision
        Assert.Equal(1L, Ok(await Svc.GetAsync(u.Id, "focusMode", null, null)).Revision);
        // the same key in another screen is another row
        Ok(await Svc.PutAsync(u.Id, "columns", null, "a.list", 0, J("{}")));
        Ok(await Svc.PutAsync(u.Id, "columns", null, "b.list", 0, J("{}")));
    }

    [PostgresFact]
    public async Task Concurrent_writers_of_one_row_produce_exactly_one_winner()
    {
        await StartPrefs();
        var u = await NewPerson();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Svc.PutAsync(u.Id, "language", null, null, 0, J(i % 2 == 0 ? "\"ar\"" : "\"en\""))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.Equal(7, results.Count(r => r.Status == AccessStatus.PreconditionFailed && r.CurrentRevision == 1));
        var next = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Svc.PutAsync(u.Id, "language", null, null, 1, J("\"ar\""))));
        Assert.Equal(1, next.Count(r => r.IsOk));
        Assert.Equal(2L, Ok(await Svc.GetAsync(u.Id, "language", null, null)).Revision);
    }

    [PostgresFact]
    public async Task The_number_of_rows_per_user_is_capped_and_replacing_still_works_at_the_cap()
    {
        await StartPrefs();
        var u = await NewPerson();
        var other = await NewPerson();
        var cap = UserPreferenceRegistry.MaxRowsPerUser;
        foreach (var batch in Enumerable.Range(0, cap).Chunk(10))                                                       // ten at a time: the server has a small connection limit
            foreach (var r in await Task.WhenAll(batch.Select(i => Svc.PutAsync(u.Id, "columns", null, $"screen{i}", 0, J("{}")))))
                Ok(r);
        Assert.Equal((long)cap, await Scalar<long>($"SELECT count(*) FROM {P.Table} WHERE {P.UserId} = @u", ("u", u.Id)));
        Fails(await Svc.PutAsync(u.Id, "language", null, null, 0, J("\"ar\"")), AccessStatus.Conflict, "preference_limit");
        Ok(await Svc.PutAsync(u.Id, "columns", null, "screen0", 1, J(Cols)));                                          // replacing is not creating
        Ok(await Svc.PutAsync(other.Id, "language", null, null, 0, J("\"ar\"")));                                       // the cap is per user
        Ok(await Svc.DeleteAsync(u.Id, "columns", null, "screen1", 1));
        Ok(await Svc.PutAsync(u.Id, "language", null, null, 0, J("\"ar\"")));
    }

    [PostgresFact]
    public async Task The_table_itself_refuses_a_bad_shape_whatever_the_caller()
    {
        await StartPrefs();
        var u = await NewPerson();
        string Insert(string key, string screen, string value, long revision, string? company = null, Guid? user = null) =>
            $"INSERT INTO {P.Table} ({P.Id},{P.UserId},{P.PrefKey},{P.CompanyId},{P.Screen},{P.Value},{P.Revision},{P.CreatedAtUtc},{P.UpdatedAtUtc}) VALUES (gen_random_uuid(),'{user ?? u.Id}','{key}',{company ?? "NULL"},'{screen}','{value}'::jsonb,{revision},now(),now())";
        await Exec(Insert("language", "", "\"ar\"", 1));
        async Task Refused(string sql, string constraint)
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => Exec(sql));
            Assert.True(ex.SqlState is "23514" or "23505" or "23503", ex.MessageText);
            if (constraint.Length > 0) Assert.Equal(constraint, ex.ConstraintName);
        }
        await Refused(Insert("language", "", "\"en\"", 1), P.UqGlobal);                                               // one global row per (user, key, screen)
        await Refused(Insert("Bad-Key", "", "1", 1), P.CkKey);
        await Refused(Insert("x", "Bad Screen", "1", 1), P.CkScreen);
        await Refused(Insert("x", "", "1", 0), P.CkRevision);
        await Refused(Insert("x", "", "\"" + new string('a', 16400) + "\"", 1), P.CkValue);
        await Refused(Insert("x", "", "1", 1, user: Guid.NewGuid()), P.FkUser);
        await Refused(Insert("x", "", "1", 1, company: $"'{Guid.NewGuid()}'"), P.FkCompany);
        var company = await NewCompany();
        await Exec(Insert("x", "", "1", 1, company: $"'{company}'"));
        await Refused(Insert("x", "", "2", 1, company: $"'{company}'"), P.UqCompany);
        await Exec(Insert("x", "", "1", 1, company: $"'{await NewCompany()}'"));                                       // another company: another row
    }

    private static long Stale<T>(AccessResult<T> r)
    {
        Assert.Equal(AccessStatus.PreconditionFailed, r.Status);
        return r.CurrentRevision!.Value;
    }
}
