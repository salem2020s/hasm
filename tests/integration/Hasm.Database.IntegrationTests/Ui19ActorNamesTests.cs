using Hasm.Infrastructure.Access;

namespace Hasm.Database.IntegrationTests;

/// <summary>UI19 H-7 (QA-020 B): safe actor display names without members.view, company-scoped, with a deleted flag and a hard id bound. Disposable cluster only.</summary>
public class Ui19ActorNamesTests : AccessTestBase
{
    [PostgresFact]
    public async Task A_plain_member_resolves_names_of_this_company_only_and_everything_else_is_null_and_deleted()
    {
        await StartAccess();
        var a = await NewCompany(); var b = await NewCompany();
        var adminA = await NewAdmin(a, "adminA"); var adminB = await NewAdmin(b, "adminB");
        var plainA = await NewMember(a, adminA, "plain");                                 // member without any role: no members.view
        var colleague = await NewMember(a, adminA, "coll");
        var foreign = adminB;                                                             // exists, but only a member of B

        var r = Ok(await Access.ResolveActorNamesAsync(plainA.Id, a, [colleague.Id, foreign.Id, Guid.NewGuid()]));
        Assert.Equal(3, r.Count);
        Assert.Equal((colleague.DisplayName, false), (r[0].DisplayName, r[0].Deleted));
        Assert.Equal((null, true), (r[1].DisplayName, r[1].Deleted));                      // other company's user: indistinguishable from unknown
        Assert.Equal((null, true), (r[2].DisplayName, r[2].Deleted));
        Assert.Equal(r[1].DisplayName, r[2].DisplayName);
    }

    [PostgresFact]
    public async Task A_non_member_or_foreign_company_caller_is_refused_and_ids_are_bounded()
    {
        await StartAccess();
        var a = await NewCompany(); var b = await NewCompany();
        var adminA = await NewAdmin(a, "adminA"); var adminB = await NewAdmin(b, "adminB");
        Fails(await Access.ResolveActorNamesAsync(adminB.Id, a, [adminA.Id]), AccessStatus.Forbidden);          // member of B asking about A
        Fails(await Access.ResolveActorNamesAsync(adminA.Id, a, []), AccessStatus.Invalid, "invalid_request");
        Fails(await Access.ResolveActorNamesAsync(adminA.Id, a, null), AccessStatus.Invalid, "invalid_request");
        Fails(await Access.ResolveActorNamesAsync(adminA.Id, a, [.. Enumerable.Range(0, AccessService.MaxActorLookup + 1).Select(_ => Guid.NewGuid())]), AccessStatus.Invalid, "invalid_request");
        Assert.Single(Ok(await Access.ResolveActorNamesAsync(adminA.Id, a, [adminA.Id, adminA.Id])));        // duplicates collapse
    }

    [PostgresFact]
    public async Task A_revoked_member_keeps_a_name_for_history_in_the_same_company()
    {
        await StartAccess();
        var a = await NewCompany();
        var adminA = await NewAdmin(a, "adminA");
        var gone = await NewMember(a, adminA, "gone");
        Ok(await Access.RevokeMembershipAsync(adminA.Id, a, gone.Id));
        var r = Ok(await Access.ResolveActorNamesAsync(adminA.Id, a, [gone.Id]));
        Assert.Equal(gone.DisplayName, r[0].DisplayName);                                  // a membership row (even revoked) in THIS company still names the actor of old history
    }
}
