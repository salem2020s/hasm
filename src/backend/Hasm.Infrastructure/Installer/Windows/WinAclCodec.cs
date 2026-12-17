using System.Security.AccessControl;
using System.Security.Principal;
using SysAceType = System.Security.AccessControl.AceType;

namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// Q-L22: the pure mapping between the plain-data <see cref="DirectoryAcl"/> of the installer and the binary security descriptor of Windows (self-relative bytes in, owner SID and ACL bytes out). It uses only the managed
/// System.Security.AccessControl types (no OS call), so every rule is tested on every host. Principals are read back as SID strings (locale independent; <see cref="AclPrincipals"/> knows the well-known SIDs); anything the
/// installer cannot judge (an ACE that is not a plain allow or deny, no DACL, no owner) makes the whole read null so the caller fails closed.
/// </summary>
internal static class WinAclCodec
{
    // file access mask bits
    internal const int ReadData = 0x1, WriteData = 0x2, AppendData = 0x4, ReadEa = 0x8, WriteEa = 0x10, ExecuteBit = 0x20, DeleteChild = 0x40, ReadAttr = 0x80, WriteAttr = 0x100;
    internal const int DeleteBit = 0x10000, ReadControl = 0x20000, WriteDac = 0x40000, WriteOwner = 0x80000, Synchronize = 0x100000;
    internal const int GenericAll = 0x10000000, GenericExecute = 0x20000000, GenericWrite = 0x40000000;
    internal const int GenericRead = unchecked((int)0x80000000);

    internal static int MaskFor(AceRights r)
    {
        var m = 0;
        if ((r & AceRights.Read) != 0) m |= ReadData | ReadEa | ReadAttr | ReadControl | Synchronize;
        if ((r & AceRights.Execute) != 0) m |= ExecuteBit | ReadAttr | ReadControl | Synchronize;
        if ((r & (AceRights.Write | AceRights.CreateChild)) != 0) m |= WriteData | AppendData | WriteEa | WriteAttr | Synchronize;
        if ((r & AceRights.Delete) != 0) m |= DeleteBit | DeleteChild;
        if ((r & AceRights.ChangePermissions) != 0) m |= WriteDac;
        if ((r & AceRights.TakeOwnership) != 0) m |= WriteOwner;
        return m;
    }

    /// <summary>Every right the mask grants (conservative: a group counts as granted when its primary bit is present, so an over-grant is never under-reported). Generic bits expand like the OS does.</summary>
    internal static AceRights RightsOf(int mask)
    {
        var r = AceRights.None;
        if ((mask & GenericAll) != 0) return AceRights.Read | AceRights.Execute | AceRights.Write | AceRights.Delete | AceRights.ChangePermissions | AceRights.TakeOwnership | AceRights.CreateChild;
        if ((mask & (ReadData | GenericRead)) != 0) r |= AceRights.Read;
        if ((mask & (ExecuteBit | GenericExecute)) != 0) r |= AceRights.Execute;
        if ((mask & (WriteData | AppendData | GenericWrite)) != 0) r |= AceRights.Write | AceRights.CreateChild;
        if ((mask & (DeleteBit | DeleteChild)) != 0) r |= AceRights.Delete;
        if ((mask & WriteDac) != 0) r |= AceRights.ChangePermissions;
        if ((mask & WriteOwner) != 0) r |= AceRights.TakeOwnership;
        return r;
    }

    internal static AceFlags FlagsFor(AceInheritance i)
    {
        var f = AceFlags.None;
        if ((i & AceInheritance.Subfolders) != 0) f |= AceFlags.ContainerInherit;
        if ((i & AceInheritance.Files) != 0) f |= AceFlags.ObjectInherit;
        if ((i & AceInheritance.ThisFolder) == 0 && f != AceFlags.None) f |= AceFlags.InheritOnly;
        return f;
    }

    internal static AceInheritance InheritanceOf(AceFlags f)
    {
        var i = AceInheritance.None;
        if ((f & AceFlags.InheritOnly) == 0) i |= AceInheritance.ThisFolder;
        if ((f & AceFlags.ContainerInherit) != 0) i |= AceInheritance.Subfolders;
        if ((f & AceFlags.ObjectInherit) != 0) i |= AceInheritance.Files;
        return i;
    }

    /// <summary>Decodes a self-relative security descriptor; null for anything that cannot be judged (fail closed).</summary>
    internal static DirectoryAcl? Decode(byte[]? descriptor)
    {
        if (descriptor is null || descriptor.Length < 20) return null;
        try
        {
            var sd = new RawSecurityDescriptor(descriptor, 0);
            if (sd.Owner is null || sd.DiscretionaryAcl is null) return null;
            if ((sd.ControlFlags & ControlFlags.DiscretionaryAclPresent) == 0) return null;
            var entries = new List<AclEntry>();
            foreach (var ace in sd.DiscretionaryAcl)
            {
                if (ace is not CommonAce c || c.AceType is not (SysAceType.AccessAllowed or SysAceType.AccessDenied) || c.IsCallback || c.AceQualifier is not (AceQualifier.AccessAllowed or AceQualifier.AccessDenied)) return null;
                entries.Add(new AclEntry(c.SecurityIdentifier.Value, c.AceQualifier == AceQualifier.AccessDenied ? Hasm.Infrastructure.Installer.AceType.Deny : Hasm.Infrastructure.Installer.AceType.Allow,
                    RightsOf(c.AccessMask), InheritanceOf(c.AceFlags), (c.AceFlags & AceFlags.Inherited) != 0));
            }
            return new DirectoryAcl(sd.Owner.Value, (sd.ControlFlags & ControlFlags.DiscretionaryAclProtected) != 0, entries);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException or IndexOutOfRangeException) { return null; }
    }

    /// <summary>Encodes the plan: the owner SID bytes and the ACL bytes, or null when a principal cannot be resolved to a SID or the plan has no entry or an unsupported shape (nothing is applied then).</summary>
    internal static (byte[] Owner, byte[] Dacl)? Encode(DirectoryAcl plan, Func<string, SecurityIdentifier?> resolve)
    {
        if (plan?.Owner is null || plan.Entries is null || plan.Entries.Count == 0 || !plan.InheritanceProtected) return null;
        var owner = resolve(plan.Owner);
        if (owner is null) return null;
        var acl = new RawAcl(2, plan.Entries.Count);
        var i = 0;
        foreach (var e in plan.Entries)
        {
            if (e.Inherited) return null;                           // an inherited entry cannot be written; a protected plan has none
            var sid = resolve(e.Principal);
            var mask = MaskFor(e.Rights);
            if (sid is null || mask == 0) return null;
            acl.InsertAce(i++, new CommonAce(FlagsFor(e.Inheritance), e.Type == Hasm.Infrastructure.Installer.AceType.Deny ? AceQualifier.AccessDenied : AceQualifier.AccessAllowed, mask, sid, false, null));
        }
        var ownerBytes = new byte[owner.BinaryLength]; owner.GetBinaryForm(ownerBytes, 0);
        var aclBytes = new byte[acl.BinaryLength]; acl.GetBinaryForm(aclBytes, 0);
        return (ownerBytes, aclBytes);
    }
}
