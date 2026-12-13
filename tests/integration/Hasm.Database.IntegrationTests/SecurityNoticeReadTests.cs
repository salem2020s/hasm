using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Security;
using Npgsql;
using SN = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNotice;
using SR = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNoticeRead;
using EF = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 4.1 S5 read side (no migration, no privilege change): the audience of a security notice is decided from the database; a user never sees a notice outside the audience; fail closed.</summary>
public class SecurityNoticeReadTests : AuditTestBase
{
    private SecurityNoticeService Svc = null!;
    private Guid Evt;

    private async Task<Guid> NewUser(string login, bool admin = false, short state = 0)
    {
        var id = Guid.NewGuid();
        await Exec($"INSERT INTO {U.Table} ({U.Id},{U.Login},{U.DisplayName},{U.PasswordHash},{U.State},{U.IsIdentityAdministrator},{U.CreatedAtUtc},{U.StateChangedAtUtc},{U.PasswordChangedAtUtc}) VALUES (@i,@l,'D',repeat('h',64),@s,@a,now(),now(),now())", ("i", id), ("l", login), ("s", state), ("a", admin));
        return id;
    }

    private async Task<Guid> Notice(Guid? user, bool admins, short code, Guid? subject = null)
    {
        var id = Guid.NewGuid();
        await Exec($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceUserId},{SN.AudienceAdmins},{SN.SubjectUserId},{SN.Code},{SN.AuditEventId}) VALUES (@i,now(),@u,@a,@s,@c,@e)",
            ("i", id), ("u", (object?)user ?? DBNull.Value), ("a", admins), ("s", (object?)subject ?? DBNull.Value), ("c", code), ("e", Evt));
        Clock.Advance(TimeSpan.FromSeconds(1));
        return id;
    }

    private async Task Start()
    {
        await StartAccess();
        await NewAdmin(await NewCompany());
        Evt = await Scalar<Guid>($"SELECT {AE.EventId} FROM {AE.Table} ORDER BY {AE.OccurredAtUtc} LIMIT 1");
        Svc = new SecurityNoticeService(Options.BuildSystemConnectionString(admin: true));
    }

    public override async Task DisposeAsync()
    {
        if (Svc is not null) await Svc.DisposeAsync();
        await base.DisposeAsync();
    }

    [PostgresFact]
    public async Task A_user_sees_only_notices_addressed_to_them_and_never_the_admin_audience()
    {
        await Start();
        var a = await NewUser("nr-a"); var b = await NewUser("nr-b");
        var forA = await Notice(a, false, 3, subject: a);
        var forB = await Notice(b, false, 4, subject: b);
        await Notice(null, true, 6, subject: b);
        var listA = (await Svc.ListAsync(a)).Value!;
        Assert.Equal([forA], listA.Select(n => n.Id));
        Assert.True(listA[0].AboutYou); Assert.False(listA[0].ForAdministrators); Assert.Null(listA[0].AuditEventId);
        Assert.Equal([forB], (await Svc.ListAsync(b)).Value!.Select(n => n.Id));
        Assert.Equal(1, (await Svc.UnreadCountAsync(a)).Value);
    }

    [PostgresFact]
    public async Task The_admin_audience_needs_an_active_non_emergency_identity_administrator_and_receipts_are_per_reader()
    {
        await Start();
        var a1 = await NewUser("nr-adm1", true); var a2 = await NewUser("nr-adm2", true);
        var plain = await NewUser("nr-plain"); var disabled = await NewUser("nr-dis", true, 1); var emergency = await NewUser("nr-em", true);
        await Exec($"UPDATE {U.Table} SET {EF.IsEmergency} = true WHERE {U.Id} = @i", ("i", emergency));
        var n = await Notice(null, true, 5, subject: plain);
        foreach (var denied in new[] { plain, disabled, emergency, Guid.NewGuid(), Guid.Empty })
            Assert.Empty((await Svc.ListAsync(denied)).Value ?? []);
        Assert.Equal(AccessStatus.Forbidden, (await Svc.ListAsync(Guid.Empty)).Status);
        var v = Assert.Single((await Svc.ListAsync(a1)).Value!);
        Assert.Equal((n, true, false, false, Evt), (v.Id, v.ForAdministrators, v.AboutYou, v.IsRead, v.AuditEventId));   // another user is the subject: not flagged, identity not served
        await Exec($"INSERT INTO {SR.Table} ({SR.NoticeId},{SR.UserId},{SR.ReadAtUtc}) VALUES (@n,@a,now())", ("n", n), ("a", a1));
        Assert.True(Assert.Single((await Svc.ListAsync(a1)).Value!).IsRead);
        Assert.False(Assert.Single((await Svc.ListAsync(a2)).Value!).IsRead);             // a1's receipt never hides it from a2
        Assert.Empty((await Svc.ListAsync(a1, unreadOnly: true)).Value!);
        Assert.Single((await Svc.ListAsync(a2, unreadOnly: true)).Value!);
    }

    [PostgresFact]
    public async Task A_user_notice_read_mark_is_honoured_texts_are_bilingual_and_unknown_codes_stay_visible_and_page_size_is_bounded()
    {
        await Start();
        var a = await NewUser("nr-t");
        var known = await Notice(a, false, SecurityNoticeCatalog.RecoveryExecuted);
        var unknown = await Notice(a, false, 999);
        await Exec($"UPDATE {SN.Table} SET {SN.ReadAtUtc} = now() WHERE {SN.Id} = @i", ("i", known));
        var list = (await Svc.ListAsync(a)).Value!;
        Assert.Equal([unknown, known], list.Select(x => x.Id));                           // newest first
        Assert.Equal([false, true], list.Select(x => x.IsRead));
        Assert.All(list, x => { Assert.False(string.IsNullOrWhiteSpace(x.TextAr)); Assert.False(string.IsNullOrWhiteSpace(x.TextEn)); });
        Assert.Single((await Svc.ListAsync(a, pageSize: 1)).Value!);
        Assert.Single((await Svc.ListAsync(a, pageSize: 0)).Value!);                       // clamped to 1
        Assert.Equal(2, (await Svc.ListAsync(a, pageSize: int.MaxValue)).Value!.Count);    // clamped to the maximum
    }
}
