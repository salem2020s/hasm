namespace Hasm.Infrastructure.Installer;

/// <summary>
/// Phase 4.5 E4 S1b, Q4 solution (owner decision D-544: secure fail-closed defaults, least privilege): the DESIRED ACL of each area as plain data, derived from <see cref="AclPolicy"/> (never a second table).
/// A later slice that touches the OS applies exactly this plan (create the directory, break inheritance, write these entries, set the owner, read the ACL back and run <see cref="AclPolicy.Evaluate"/>; any difference aborts).
/// The plan breaks inheritance on the PROGRAM tree as well, so CREATOR OWNER and ALL APPLICATION PACKAGES from Program Files never reach it (the service is not an AppContainer and needs neither).
/// This code builds data only; applying it on Windows is NOT VERIFIED.
/// </summary>
public static class AclPlan
{
    /// <summary>Rights used for a level in a plan: the smallest rights set that satisfies the minimum (so a plan is least privilege by construction).</summary>
    public static AceRights RightsFor(AclLevel level) => level switch
    {
        AclLevel.Read => AceRights.Read | AceRights.Execute,
        AclLevel.Modify => AceRights.Read | AceRights.Execute | AceRights.Write | AceRights.Delete | AceRights.CreateChild,
        AclLevel.Full => AceRights.Read | AceRights.Execute | AceRights.Write | AceRights.Delete | AceRights.CreateChild | AceRights.ChangePermissions | AceRights.TakeOwnership,
        _ => AceRights.None,
    };

    /// <summary>The owner every planned directory gets: Administrators (SYSTEM or Administrators are the only owners <see cref="AclPolicy.OwnerAllowed"/> accepts; TrustedInstaller is left to Windows servicing).</summary>
    public const string PlannedOwner = @"BUILTIN\Administrators";

    public static DirectoryAcl For(LayoutArea area, InstallLayout layout)
    {
        if (area == LayoutArea.Ancestor) throw new ArgumentOutOfRangeException(nameof(area), "Ancestors are never changed by the installer; they are only verified.");
        var entries = new List<AclEntry>();
        foreach (var rule in AclPolicy.RulesFor(area).Where(r => r.Min > AclLevel.None))
        {
            var principal = rule.Who switch
            {
                PrincipalClass.System => "NT AUTHORITY\\SYSTEM",
                PrincipalClass.Administrators => @"BUILTIN\Administrators",
                PrincipalClass.ServiceAccount => layout.ServiceAccountSid ?? layout.ServiceAccount,
                _ => throw new InvalidOperationException("A required rule names a principal the plan cannot spell: " + rule.Who),
            };
            entries.Add(new AclEntry(principal, AceType.Allow, RightsFor(rule.Who is PrincipalClass.System or PrincipalClass.Administrators ? AclLevel.Full : rule.Min), AceInheritance.All));
        }
        // Design section 4: Users may read and execute the program tree (an optional row of the table, granted because the design says so explicitly).
        if (area == LayoutArea.Program) entries.Add(new AclEntry(@"BUILTIN\Users", AceType.Allow, RightsFor(AclLevel.Read), AceInheritance.All));
        // The data root: Users may list it (traverse) but only on the folder itself; nothing flows to children.
        if (area == LayoutArea.DataRoot) entries.Add(new AclEntry(@"BUILTIN\Users", AceType.Allow, RightsFor(AclLevel.Read), AceInheritance.ThisFolder));
        return new DirectoryAcl(PlannedOwner, InheritanceProtected: true, entries);
    }

    /// <summary>The whole plan, in a fixed order (deterministic).</summary>
    public static IReadOnlyDictionary<LayoutArea, DirectoryAcl> ForAll(InstallLayout layout) =>
        AclPolicy.RequiredAreas.ToDictionary(a => a, a => For(a, layout));
}
