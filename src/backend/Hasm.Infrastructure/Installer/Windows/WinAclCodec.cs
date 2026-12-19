using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// Q-L22: the pure mapping between the plain-data <see cref="DirectoryAcl"/> of the installer and the binary security descriptor of Windows (self-relative bytes in, owner SID and ACL bytes out). It parses and builds the documented
/// binary layouts itself (SECURITY_DESCRIPTOR_RELATIVE, ACL, ACCESS_ALLOWED/DENIED_ACE, SID) with strict bounds checks and NO OS type (the managed System.Security.AccessControl types throw on non-Windows hosts), so every rule is tested
/// on every host. Principals are read back as SID strings (locale independent; <see cref="AclPrincipals"/> knows the well-known SIDs); anything the installer cannot judge (an ACE that is not a plain allow or deny, no DACL, no owner,
/// any structure that does not parse exactly) makes the whole read null so the caller fails closed.
/// </summary>
internal static class WinAclCodec
{
    internal const int ReadData = 0x1, WriteData = 0x2, AppendData = 0x4, ReadEa = 0x8, WriteEa = 0x10, ExecuteBit = 0x20, DeleteChild = 0x40, ReadAttr = 0x80, WriteAttr = 0x100;
    internal const int DeleteBit = 0x10000, ReadControl = 0x20000, WriteDac = 0x40000, WriteOwner = 0x80000, Synchronize = 0x100000;
    internal const int GenericAll = 0x10000000, GenericExecute = 0x20000000, GenericWrite = 0x40000000;
    internal const int GenericRead = unchecked((int)0x80000000);
    internal const byte ObjectInherit = 0x1, ContainerInherit = 0x2, InheritOnly = 0x8, InheritedAce = 0x10;
    internal const byte AccessAllowedType = 0, AccessDeniedType = 1;
    internal const ushort DaclPresent = 0x4, DaclProtected = 0x1000, SelfRelative = 0x8000;
    private const int MaxAces = 1024;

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

    internal static byte FlagsFor(AceInheritance i)
    {
        byte f = 0;
        if ((i & AceInheritance.Subfolders) != 0) f |= ContainerInherit;
        if ((i & AceInheritance.Files) != 0) f |= ObjectInherit;
        if ((i & AceInheritance.ThisFolder) == 0 && f != 0) f |= InheritOnly;
        return f;
    }

    internal static AceInheritance InheritanceOf(byte f)
    {
        var i = AceInheritance.None;
        if ((f & InheritOnly) == 0) i |= AceInheritance.ThisFolder;
        if ((f & ContainerInherit) != 0) i |= AceInheritance.Subfolders;
        if ((f & ObjectInherit) != 0) i |= AceInheritance.Files;
        return i;
    }

    internal static byte[]? SidBytes(string? sid)
    {
        if (sid is null || !AclPrincipals.IsSid(sid)) return null;
        var parts = sid.Trim().Split('-');
        if (parts.Length < 4 || !string.Equals(parts[0], "S", StringComparison.OrdinalIgnoreCase) || parts[1] != "1") return null;
        if (!ulong.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var authority) || authority > 0xFFFFFFFFFFFFUL) return null;
        var subs = parts.Length - 3;
        if (subs is < 1 or > 15) return null;
        var b = new byte[8 + 4 * subs];
        b[0] = 1; b[1] = (byte)subs;
        for (var i = 0; i < 6; i++) b[2 + i] = (byte)(authority >> (8 * (5 - i)));
        for (var i = 0; i < subs; i++)
        {
            if (!uint.TryParse(parts[3 + i], NumberStyles.None, CultureInfo.InvariantCulture, out var v)) return null;
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8 + 4 * i), v);
        }
        return b;
    }

    private static string? SidAt(byte[] d, int offset, int limit, out int length)
    {
        length = 0;
        if (offset < 0 || offset + 8 > limit || d[offset] != 1) return null;
        int subs = d[offset + 1];
        if (subs is < 1 or > 15) return null;
        var len = 8 + 4 * subs;
        if (offset + len > limit) return null;
        length = len;
        ulong authority = 0;
        for (var i = 0; i < 6; i++) authority = (authority << 8) | d[offset + 2 + i];
        var sb = new StringBuilder("S-1-").Append(authority.ToString(CultureInfo.InvariantCulture));
        for (var i = 0; i < subs; i++) sb.Append('-').Append(BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(offset + 8 + 4 * i)).ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    internal static DirectoryAcl? Decode(byte[]? d)
    {
        if (d is null || d.Length < 20 || d[0] != 1) return null;
        var control = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(2));
        if ((control & SelfRelative) == 0 || (control & DaclPresent) == 0) return null;
        long ownerOff = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(4)), daclOff = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(16));
        if (ownerOff < 20 || daclOff < 20 || ownerOff >= d.Length || daclOff + 8 > d.Length) return null;
        var owner = SidAt(d, (int)ownerOff, d.Length, out _);
        if (owner is null) return null;
        var o = (int)daclOff;
        if (d[o] is not (2 or 4)) return null;
        int aclSize = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + 2)), count = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + 4));
        if (aclSize < 8 || o + aclSize > d.Length || count > MaxAces) return null;
        var end = o + aclSize; var p = o + 8;
        var entries = new List<AclEntry>();
        for (var i = 0; i < count; i++)
        {
            if (p + 8 > end) return null;
            var type = d[p]; var flags = d[p + 1]; int size = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p + 2));
            if (type is not (AccessAllowedType or AccessDeniedType) || size < 16 || p + size > end) return null;
            var mask = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p + 4));
            var sid = SidAt(d, p + 8, p + size, out var len);
            if (sid is null || 8 + len != size) return null;
            entries.Add(new AclEntry(sid, type == AccessDeniedType ? AceType.Deny : AceType.Allow, RightsOf(mask), InheritanceOf(flags), (flags & InheritedAce) != 0));
            p += size;
        }
        if (p != end) return null;
        return new DirectoryAcl(owner, (control & DaclProtected) != 0, entries);
    }

    internal static (byte[] Owner, byte[] Dacl)? Encode(DirectoryAcl plan, Func<string, string?> resolve)
    {
        if (plan?.Owner is null || plan.Entries is null || plan.Entries.Count == 0 || plan.Entries.Count > MaxAces || !plan.InheritanceProtected) return null;
        var owner = SidBytes(resolve(plan.Owner));
        if (owner is null) return null;
        var aces = new List<byte[]>();
        foreach (var e in plan.Entries)
        {
            if (e.Inherited) return null;
            var sid = SidBytes(resolve(e.Principal));
            var mask = MaskFor(e.Rights);
            if (sid is null || mask == 0) return null;
            var ace = new byte[8 + sid.Length];
            ace[0] = e.Type == AceType.Deny ? AccessDeniedType : AccessAllowedType; ace[1] = FlagsFor(e.Inheritance);
            BinaryPrimitives.WriteUInt16LittleEndian(ace.AsSpan(2), (ushort)ace.Length); BinaryPrimitives.WriteInt32LittleEndian(ace.AsSpan(4), mask);
            sid.CopyTo(ace, 8); aces.Add(ace);
        }
        var size = 8 + aces.Sum(a => a.Length);
        if (size > ushort.MaxValue) return null;
        var acl = new byte[size]; acl[0] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(acl.AsSpan(2), (ushort)size); BinaryPrimitives.WriteUInt16LittleEndian(acl.AsSpan(4), (ushort)aces.Count);
        var q = 8; foreach (var a in aces) { a.CopyTo(acl, q); q += a.Length; }
        return (owner, acl);
    }

    /// <summary>Builds a self-relative descriptor (owner first, then the DACL) the way the OS returns one; used by the in-memory test seam.</summary>
    internal static byte[] BuildDescriptor(byte[] ownerSid, byte[] dacl, bool daclProtected)
    {
        var d = new byte[20 + ownerSid.Length + dacl.Length];
        d[0] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(2), (ushort)(SelfRelative | DaclPresent | (daclProtected ? DaclProtected : 0)));
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(4), 20);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(16), (uint)(20 + ownerSid.Length));
        ownerSid.CopyTo(d, 20); dacl.CopyTo(d, 20 + ownerSid.Length);
        return d;
    }
}
