using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Notes;
using Npgsql;
using Co = Hasm.Infrastructure.SystemDatabase.SystemSchema.Company;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;
using N = Hasm.Infrastructure.SystemDatabase.SystemSchema.PersonalNote;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Personal notes (W2-S8, D-296 P2, D-306; system migration 0044) against a real disposable PostgreSQL system database: privacy between users (another user's note is simply not found, whatever the id), company scope and active membership,
/// optimistic concurrency, persistence across a new service instance, text validation, the per-user cap, and the shape guards of the table itself.
/// </summary>
public class PersonalNoteTests : AccessTestBase
{
    private PersonalNoteService Svc = null!;

    private async Task StartNotes(PersonalNoteLimits? limits = null)
    {
        await StartAccess();
        Svc = new PersonalNoteService(Options.BuildSystemConnectionString(admin: true), Clock, limits);
    }

    public override async Task DisposeAsync()
    {
        if (Svc is not null) await Svc.DisposeAsync();
        await base.DisposeAsync();
    }

    private static readonly PersonalNoteFilter Everything = new(null, false);

    [PostgresFact]
    public async Task A_note_is_created_read_changed_listed_and_deleted_with_a_revision()
    {
        await StartNotes();
        var u = await NewPerson();
        var created = Ok(await Svc.CreateAsync(u.Id, null, "  Call the supplier  ", "ملاحظة\nسطر ثان", default));
        Assert.Equal((1L, "Call the supplier", "ملاحظة\nسطر ثان", (Guid?)null), (created.Revision, created.Title, created.Body, created.CompanyId));
        Assert.Equal(created, Ok(await Svc.GetAsync(u.Id, created.Id)));
        Clock.Advance(TimeSpan.FromMinutes(5));
        var changed = Ok(await Svc.UpdateAsync(u.Id, created.Id, 1, "Call the supplier today", "", default));
        Assert.Equal((2L, "", created.CreatedAtUtc), (changed.Revision, changed.Body, changed.CreatedAtUtc));
        Assert.True(changed.UpdatedAtUtc > created.UpdatedAtUtc);
        Clock.Advance(TimeSpan.FromMinutes(1));
        var second = Ok(await Svc.CreateAsync(u.Id, null, "Second", "body of five", default));
        var list = Ok(await Svc.ListAsync(u.Id, Everything));
        Assert.Equal(["Second", "Call the supplier today"], list.Select(n => n.Title));
        Assert.Equal(12, list[0].BodyLength);                                                                         // the list carries the length, never the text
        Ok(await Svc.DeleteAsync(u.Id, second.Id, 1));
        Fails(await Svc.GetAsync(u.Id, second.Id), AccessStatus.NotFound, "note_not_found");
        Assert.Single(Ok(await Svc.ListAsync(u.Id, Everything)));
    }

    [PostgresFact]
    public async Task Notes_persist_for_a_new_service_instance()
    {
        await StartNotes();
        var u = await NewPerson();
        var n = Ok(await Svc.CreateAsync(u.Id, null, "Keep", "me", default));
        await using var again = new PersonalNoteService(Options.BuildSystemConnectionString(admin: true), Clock);
        Assert.Equal("me", Ok(await again.GetAsync(u.Id, n.Id)).Body);
    }

    [PostgresFact]
    public async Task One_user_can_never_read_change_delete_or_list_the_notes_of_another()
    {
        await StartNotes();
        var company = await NewCompany();
        var admin = await NewAdmin(company);                                                                         // even a company administrator
        var a = await NewMember(company, admin, "alice");
        var b = await NewMember(company, admin, "bobby");
        var secret = Ok(await Svc.CreateAsync(a.Id, null, "A secret", "alice only", default));
        var scoped = Ok(await Svc.CreateAsync(a.Id, company, "A company note", "alice only too", default));
        foreach (var other in new[] { b.Id, admin.Id })
        {
            foreach (var id in new[] { secret.Id, scoped.Id })
            {
                Fails(await Svc.GetAsync(other, id), AccessStatus.NotFound, "note_not_found");
                Fails(await Svc.UpdateAsync(other, id, 1, "hijack", "x", default), AccessStatus.NotFound, "note_not_found");
                Fails(await Svc.DeleteAsync(other, id, 1), AccessStatus.NotFound, "note_not_found");
            }
            Assert.Empty(Ok(await Svc.ListAsync(other, Everything)));
            Assert.Empty(Ok(await Svc.ListAsync(other, new PersonalNoteFilter(company, false))));
        }
        Fails(await Svc.GetAsync(a.Id, Guid.NewGuid()), AccessStatus.NotFound, "note_not_found");                     // an unknown id answers exactly like another user's
        var untouched = Ok(await Svc.GetAsync(a.Id, secret.Id));
        Assert.Equal(("A secret", "alice only", 1L), (untouched.Title, untouched.Body, untouched.Revision));
    }

    [PostgresFact]
    public async Task A_company_note_needs_active_membership_and_is_hidden_when_it_ends()
    {
        await StartNotes();
        var company = await NewCompany();
        var other = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var outsider = await NewPerson("outsider");
        Fails(await Svc.CreateAsync(outsider.Id, company, "x", "y", default), AccessStatus.Forbidden, "forbidden");
        Fails(await Svc.CreateAsync(member.Id, other, "x", "y", default), AccessStatus.Forbidden, "forbidden");           // a member of ANOTHER company only
        Fails(await Svc.CreateAsync(member.Id, Guid.NewGuid(), "x", "y", default), AccessStatus.Forbidden, "forbidden");  // an unknown company is indistinguishable
        Fails(await Svc.ListAsync(outsider.Id, new PersonalNoteFilter(company, false)), AccessStatus.Forbidden, "forbidden");
        Fails(await Svc.CreateAsync(member.Id, Guid.Empty, "x", "y", default), AccessStatus.Invalid, "invalid_scope");
        var inCompany = Ok(await Svc.CreateAsync(member.Id, company, "Company note", "body", default));
        var plain = Ok(await Svc.CreateAsync(member.Id, null, "Plain note", "body", default));
        Assert.Equal(2, Ok(await Svc.ListAsync(member.Id, Everything)).Count);
        Assert.Equal([inCompany.Id], Ok(await Svc.ListAsync(member.Id, new PersonalNoteFilter(company, false))).Select(n => n.Id));
        Assert.Equal([plain.Id], Ok(await Svc.ListAsync(member.Id, new PersonalNoteFilter(null, true))).Select(n => n.Id));
        Fails(await Svc.ListAsync(member.Id, new PersonalNoteFilter(company, true)), AccessStatus.Invalid, "invalid_scope");
        // the company stops being Ready: its notes are hidden, not deleted, and come back untouched
        await Exec($"UPDATE {Co.Table} SET {Co.ProvisioningState} = {(short)ProvisioningState.Failed} WHERE {Co.Id} = @c", ("c", company));
        Assert.Equal([plain.Id], Ok(await Svc.ListAsync(member.Id, Everything)).Select(n => n.Id));
        Fails(await Svc.GetAsync(member.Id, inCompany.Id), AccessStatus.NotFound, "note_not_found");
        Fails(await Svc.UpdateAsync(member.Id, inCompany.Id, 1, "t", "b", default), AccessStatus.NotFound, "note_not_found");
        Fails(await Svc.DeleteAsync(member.Id, inCompany.Id, 1), AccessStatus.NotFound, "note_not_found");
        await Exec($"UPDATE {Co.Table} SET {Co.ProvisioningState} = {(short)ProvisioningState.Ready} WHERE {Co.Id} = @c", ("c", company));
        Assert.Equal(1L, Ok(await Svc.GetAsync(member.Id, inCompany.Id)).Revision);
        // the same once the membership is revoked
        await Exec($"UPDATE {M.Table} SET {M.RevokedAtUtc} = now() WHERE {M.UserId} = @u AND {M.CompanyId} = @c", ("u", member.Id), ("c", company));
        Fails(await Svc.GetAsync(member.Id, inCompany.Id), AccessStatus.NotFound, "note_not_found");
        Assert.Equal([plain.Id], Ok(await Svc.ListAsync(member.Id, Everything)).Select(n => n.Id));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM {N.Table} WHERE {N.CompanyId} = @c", ("c", company)));   // kept
    }

    [PostgresFact]
    public async Task Concurrency_is_a_revision_per_note_and_a_change_never_moves_owner_or_company()
    {
        await StartNotes();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var u = await NewMember(company, admin);
        var n = Ok(await Svc.CreateAsync(u.Id, company, "T", "B", default));
        Fails(await Svc.UpdateAsync(u.Id, n.Id, null, "T2", "B2", default), AccessStatus.PreconditionRequired);
        Fails(await Svc.DeleteAsync(u.Id, n.Id, null), AccessStatus.PreconditionRequired);
        Ok(await Svc.UpdateAsync(u.Id, n.Id, 1, "T2", "B2", default));
        Assert.Equal(2L, Stale(await Svc.UpdateAsync(u.Id, n.Id, 1, "T3", "B3", default)));                              // the current revision is reported
        Assert.Equal(2L, Stale(await Svc.DeleteAsync(u.Id, n.Id, 1)));
        var now = Ok(await Svc.GetAsync(u.Id, n.Id));
        Assert.Equal(("T2", "B2", 2L, (Guid?)company), (now.Title, now.Body, now.Revision, now.CompanyId));
        Ok(await Svc.DeleteAsync(u.Id, n.Id, 2));
    }

    [PostgresFact]
    public async Task Text_is_validated_with_stable_codes_and_nothing_is_stored_on_refusal()
    {
        await StartNotes(new PersonalNoteLimits(500, 100));
        var u = await NewPerson();
        foreach (var (title, body, code) in new (string?, string?, string)[]
        {
            (null, "b", "title_required"), ("   ", "b", "title_required"), (new string('t', 201), "b", "title_too_long"), ("t", null, "invalid_body"),
            ("t", new string('b', 101), "body_too_long"), ("two\nlines", "b", "invalid_text"), ("t\u0000", "b", "invalid_text"), ("t", "bad‮text", "invalid_text"),
            ("t", "bad" + (char)0xD800, "invalid_text"),
        })
            Fails(await Svc.CreateAsync(u.Id, null, title, body, default), AccessStatus.Invalid, code);
        Ok(await Svc.CreateAsync(u.Id, null, new string('t', 200), new string('ب', 100), default));                          // exactly at the limits, multi-byte
        Ok(await Svc.CreateAsync(u.Id, null, "ok", "tab\tand\r\nnewline \U0001F600 ‏RLM", default));
        var n = Ok(await Svc.CreateAsync(u.Id, null, "x", "", default));
        Fails(await Svc.UpdateAsync(u.Id, n.Id, 1, "", "b", default), AccessStatus.Invalid, "title_required");
        Assert.Equal(3L, await Scalar<long>($"SELECT count(*) FROM {N.Table}"));
        Assert.Equal(1L, Ok(await Svc.GetAsync(u.Id, n.Id)).Revision);
    }

    [PostgresFact]
    public async Task The_per_user_cap_is_exact_under_concurrent_creates_and_per_user()
    {
        await StartNotes(new PersonalNoteLimits(5, 100));
        var u = await NewPerson();
        var other = await NewPerson("other");
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Svc.CreateAsync(u.Id, null, "n" + i, "b", default)));
        Assert.Equal(5, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Equal((AccessStatus.Conflict, "note_limit"), (r.Status, r.Code)));
        Ok(await Svc.CreateAsync(other.Id, null, "mine", "b", default));                                                // the cap is per user
        var first = Ok(await Svc.ListAsync(u.Id, Everything))[0];
        Ok(await Svc.DeleteAsync(u.Id, first.Id, 1));
        Ok(await Svc.CreateAsync(u.Id, null, "again", "b", default));
    }

    [PostgresFact]
    public async Task The_table_itself_refuses_a_row_that_breaks_the_shape()
    {
        await StartNotes();
        var u = await NewPerson();
        Task Insert(string title, string body, long revision) => Exec(
            $"INSERT INTO {N.Table} ({N.Id},{N.UserId},{N.Title},{N.Body},{N.Revision},{N.CreatedAtUtc},{N.UpdatedAtUtc}) VALUES (gen_random_uuid(),@u,@t,@b,@r,now(),now())", ("u", u.Id), ("t", title), ("b", body), ("r", revision));
        Assert.Equal(N.CkTitle, (await Assert.ThrowsAsync<PostgresException>(() => Insert("", "b", 1))).ConstraintName);
        Assert.Equal(N.CkBody, (await Assert.ThrowsAsync<PostgresException>(() => Insert("t", new string('x', 60001), 1))).ConstraintName);
        Assert.Equal(N.CkRevision, (await Assert.ThrowsAsync<PostgresException>(() => Insert("t", "b", 0))).ConstraintName);
        await Insert("t", new string('x', 60000), 1);
        Assert.Equal("23503", (await Assert.ThrowsAsync<PostgresException>(() => Exec(
            $"INSERT INTO {N.Table} ({N.Id},{N.UserId},{N.Title},{N.Body},{N.Revision},{N.CreatedAtUtc},{N.UpdatedAtUtc}) VALUES (gen_random_uuid(),gen_random_uuid(),'t','b',1,now(),now())"))).SqlState);
    }

    [PostgresFact]
    public async Task The_cap_counts_only_visible_notes()
    {
        await StartNotes(new PersonalNoteLimits(2, 100));
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var u = await NewMember(company, admin);
        Ok(await Svc.CreateAsync(u.Id, company, "c1", "b", default));
        Ok(await Svc.CreateAsync(u.Id, company, "c2", "b", default));
        Fails(await Svc.CreateAsync(u.Id, null, "p", "b", default), AccessStatus.Conflict, "note_limit");
        await Exec($"UPDATE {M.Table} SET {M.RevokedAtUtc} = now() WHERE {M.UserId} = @u AND {M.CompanyId} = @c", ("u", u.Id), ("c", company));
        Ok(await Svc.CreateAsync(u.Id, null, "p1", "b", default));                                                      // the two hidden notes do not use the quota
        Ok(await Svc.CreateAsync(u.Id, null, "p2", "b", default));
        Fails(await Svc.CreateAsync(u.Id, null, "p3", "b", default), AccessStatus.Conflict, "note_limit");
        Assert.Equal(4L, await Scalar<long>($"SELECT count(*) FROM {N.Table} WHERE {N.UserId} = @u", ("u", u.Id)));      // hidden notes are kept
    }

    private static long Stale<T>(AccessResult<T> r)
    {
        Assert.Equal(AccessStatus.PreconditionFailed, r.Status);
        return r.CurrentRevision!.Value;
    }
}
