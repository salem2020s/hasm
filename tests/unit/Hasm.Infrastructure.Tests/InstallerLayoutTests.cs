using Hasm.Infrastructure.Installer;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 E4 slice S1: pure Windows path rules and layout resolution (no OS call; runs on Linux).</summary>
public sealed class InstallerLayoutTests
{
    private static readonly string[] Bases = [@"C:\Program Files", @"C:\Program Files (x86)"];

    public static LayoutRequest Default(Func<LayoutRequest, LayoutRequest>? tweak = null)
    {
        var r = LayoutRequest.FromDefaults(@"C:\Program Files", @"C:\ProgramData", Bases);
        return tweak is null ? r : tweak(r);
    }

    private static LayoutResolution Resolve(Func<LayoutRequest, LayoutRequest>? tweak = null) => InstallLayout.Resolve(Default(tweak));

    [Fact]
    public void Defaults_resolve_to_the_documented_layout()
    {
        var res = Resolve();
        Assert.True(res.Ok);
        var l = res.Layout!;
        Assert.Equal(@"C:\Program Files\HASM", l.ProgramRoot);
        Assert.Equal(@"C:\ProgramData\HASM", l.DataRoot);
        Assert.Equal(@"C:\ProgramData\HASM\config", l.ConfigDir);
        Assert.Equal(@"C:\ProgramData\HASM\secrets", l.SecretsDir);
        Assert.Equal(@"C:\ProgramData\HASM\data", l.DataDir);
        Assert.Equal(@"C:\ProgramData\HASM\logs", l.LogsDir);
        Assert.Equal(@"NT SERVICE\HASM", l.ServiceAccount);
        Assert.Empty(res.Warnings);
    }

    [Fact]
    public void Configurable_roots_service_name_and_account_are_accepted()
    {
        var res = Resolve(r => r with { DataRoot = @"D:\HasmData\prod", ProgramRoot = @"E:\Apps\Hasm", ServiceName = "HASM2" });
        Assert.True(res.Ok);
        Assert.Equal(@"NT SERVICE\HASM2", res.Layout!.ServiceAccount);
        Assert.Equal(@"D:\HasmData\prod\secrets", res.Layout.SecretsDir);
        var domain = Resolve(r => r with { ServiceAccount = @"CORP\svc-hasm" });
        Assert.True(domain.Ok);
        Assert.Equal(@"CORP\svc-hasm", domain.Layout!.ServiceAccount);
    }

    [Fact]
    public void Drive_letter_is_normalised_and_one_trailing_separator_tolerated()
    {
        var c = WindowsPathRules.Validate(@"d:\Data\Hasm\");
        Assert.True(c.Ok);
        Assert.Equal(@"D:\Data\Hasm", c.Normalized);
    }

    public static TheoryData<string?, string> PathAttacks() => new()
    {
        { null, "path_empty" }, { "", "path_empty" }, { "   ", "path_empty" },
        { @"C:\HASM\..\..\Windows", "path_dot_segment" }, { @"C:\HASM\.\x", "path_dot_segment" }, { @"C:\..\HASM", "path_dot_segment" }, { @"C:\HASM\..", "path_dot_segment" },
        { @"..\HASM", "path_relative" }, { @"HASM", "path_relative" }, { @".\HASM", "path_relative" },
        { @"\\server\share\HASM", "path_unc" }, { @"\\localhost\C$\HASM", "path_unc" },
        { @"\\?\C:\HASM", "path_device_namespace" }, { @"\\.\C:\HASM", "path_device_namespace" }, { @"\\?\UNC\server\share", "path_device_namespace" },
        { @"C:HASM", "path_drive_relative" }, { @"C:", "path_drive_relative" }, { @"C:..\x", "path_drive_relative" },
        { @"\HASM", "path_rooted_without_drive" },
        { "C:/HASM/data", "path_forward_slash" }, { @"C:\HASM/data", "path_forward_slash" },
        { @"C:\", "path_drive_root" }, { @"c:\\", "path_drive_root" },
        { @"C:\HASM\\data", "path_empty_segment" },
        { @"C:\HASM.", "path_trailing_dot_or_space" }, { @"C:\HASM ", "path_trailing_dot_or_space" }, { @"C:\HASM \data", "path_trailing_dot_or_space" }, { @"C:\HASM...\x", "path_trailing_dot_or_space" },
        { @"C:\ HASM", "path_leading_space" },
        { @"C:\HASM\data:stream", "path_stream_or_colon" }, { @"C:\HASM:$DATA", "path_stream_or_colon" },
        { @"C:\HA<SM", "path_invalid_char" }, { @"C:\HA>SM", "path_invalid_char" }, { "C:\\HA\"SM", "path_invalid_char" }, { @"C:\HA|SM", "path_invalid_char" }, { @"C:\HA?SM", "path_invalid_char" }, { @"C:\HA*SM", "path_invalid_char" },
        { @"C:\CON", "path_reserved_name" }, { @"C:\nul", "path_reserved_name" }, { @"C:\Aux\x", "path_reserved_name" }, { @"C:\PRN.txt", "path_reserved_name" }, { @"C:\com1", "path_reserved_name" },
        { @"C:\LPT9.log", "path_reserved_name" }, { @"C:\CoN.tar.gz", "path_reserved_name" }, { @"C:\CON \x", "path_trailing_dot_or_space" }, { "C:\\COM\u00B9", "path_reserved_name" }, { @"C:\CONIN$", "path_reserved_name" },
        { @"C:\PROGRA~1\HASM", "path_short_name" }, { @"C:\HASMDA~1", "path_short_name" }, { @"C:\Users\ADMINI~1\x", "path_short_name" }, { @"C:\hasm~12.txt", "path_short_name" },
        { "C:\\HA\0SM", "path_control_char" }, { "C:\\HA\nSM", "path_control_char" }, { "C:\\HA\tSM", "path_control_char" }, { "C:\\HA\u007FSM", "path_control_char" },
        { "C:\\HA\u202ESM", "path_confusable_char" }, { "C:\\HA\u200BSM", "path_confusable_char" }, { "C：\\HASM", "path_confusable_char" }, { "C:\\HASM＼x", "path_confusable_char" }, { "C:\\HASM．．", "path_confusable_char" },
    };

    [Theory]
    [MemberData(nameof(PathAttacks))]
    public void Path_attacks_are_refused_with_a_stable_code(string? path, string code)
    {
        var c = WindowsPathRules.Validate(path);
        Assert.False(c.Ok);
        Assert.Equal(code, c.Code);
        // The same value as a layout root is refused, and no layout is produced.
        var res = Resolve(r => r with { DataRoot = path });
        Assert.False(res.Ok);
        Assert.Null(res.Layout);
        Assert.Contains(res.Problems, p => p.Subject == "data_root" && p.Code == code);
    }

    [Fact]
    public void Overlong_paths_and_segments_are_refused()
    {
        Assert.Equal("path_too_long", WindowsPathRules.Validate(@"C:\" + new string('a', 101)).Code);
        Assert.Equal("path_too_long", WindowsPathRules.Validate(@"C:\" + string.Join('\\', Enumerable.Repeat(new string('a', 50), 5))).Code);
        Assert.True(WindowsPathRules.Validate(@"C:\" + new string('a', 100)).Ok);
    }

    [Theory]
    [InlineData(@"C:\Program Files\HASM")]
    [InlineData(@"D:\Daten\Hasm Prod")]
    [InlineData(@"C:\HASM.v2\data")]
    [InlineData(@"C:\Tilde~name")] // not an 8.3 alias form (more than six characters before the tilde)
    [InlineData(@"C:\ProgramData\HASM (test)")]
    [InlineData(@"C:\Конфигурация\هسم")] // legitimate non-ASCII names stay valid
    public void Plain_paths_are_accepted(string path) => Assert.True(WindowsPathRules.Validate(path).Ok);

    [Fact]
    public void Containment_is_whole_segment_and_case_insensitive()
    {
        Assert.True(WindowsPathRules.IsSameOrUnder(@"C:\ProgramData\HASM", @"c:\programdata\hasm\SECRETS"));
        Assert.True(WindowsPathRules.IsSameOrUnder(@"C:\A", @"C:\A"));
        Assert.False(WindowsPathRules.IsSameOrUnder(@"C:\ProgramData\HASM", @"C:\ProgramData\HASM2"));
        Assert.False(WindowsPathRules.IsSameOrUnder(@"C:\ProgramData\HASM", @"D:\ProgramData\HASM"));
        Assert.False(WindowsPathRules.IsSameOrUnder(@"C:\A\B", @"C:\A"));
        Assert.False(WindowsPathRules.IsSameOrUnder(@"C:\A\..\B", @"C:\A\..\B")); // invalid input never matches
    }

    [Theory]
    [InlineData(@"C:\Program Files\HASM\data", "data_root_under_program_files")]
    [InlineData(@"c:\PROGRAM FILES\HASM", "data_root_under_program_files")]
    [InlineData(@"C:\Program Files (x86)\HASM\secrets", "data_root_under_program_files")]
    [InlineData(@"C:\Program Files", "shared_system_root")]
    [InlineData(@"C:\ProgramData", "shared_system_root")]
    [InlineData(@"C:\Users", "shared_system_root")]
    [InlineData(@"C:\Windows\HASM", "system_directory_root")]
    [InlineData(@"C:\windows", "system_directory_root")]
    [InlineData(@"C:\$Recycle.Bin\HASM", "system_directory_root")]
    [InlineData(@"C:\System Volume Information\HASM", "system_directory_root")]
    [InlineData(@"C:\Users\Public\HASM", "world_writable_root")]
    public void Forbidden_data_roots_are_refused(string dataRoot, string code)
    {
        var res = Resolve(r => r with { DataRoot = dataRoot });
        Assert.False(res.Ok);
        Assert.Contains(res.Problems, p => p.Code == code && p.Subject == "data_root");
    }

    [Fact]
    public void Keys_are_never_under_a_program_files_base_even_on_another_drive_configuration()
    {
        var res = InstallLayout.Resolve(new LayoutRequest(@"D:\Apps\HASM", @"D:\Apps\Programs\HASM-data", ProgramFilesBases: [@"D:\Apps\Programs"]));
        Assert.Contains(res.Problems, p => p.Code == "data_root_under_program_files");
    }

    [Theory]
    [InlineData(@"C:\Program Files", "shared_system_root")]
    [InlineData(@"C:\Windows\HASM", "system_directory_root")]
    [InlineData(@"C:\Users\Public\HASM", "world_writable_root")]
    public void Forbidden_program_roots_are_refused(string programRoot, string code)
    {
        var res = Resolve(r => r with { ProgramRoot = programRoot });
        Assert.Contains(res.Problems, p => p.Code == code && p.Subject == "program_root");
    }

    [Theory]
    [InlineData(@"C:\ProgramData\HASM", @"C:\ProgramData\HASM\program")] // program inside data
    [InlineData(@"C:\HASM\data", @"C:\HASM")] // data inside program
    [InlineData(@"C:\ProgramData\HASM", @"C:\ProgramData\HASM")] // identical
    [InlineData(@"c:\x\HASM", @"C:\X\hasm")] // identical, different case
    public void Overlapping_program_and_data_roots_are_refused(string data, string program)
    {
        var res = Resolve(r => r with { DataRoot = data, ProgramRoot = program });
        Assert.Contains(res.Problems, p => p.Code == "roots_overlap");
    }

    [Fact]
    public void User_profile_root_is_refused_until_the_owner_decides()
    {
        var res = Resolve(r => r with { DataRoot = @"C:\Users\svc\HASM" });
        Assert.False(res.Ok);
        Assert.Contains(res.Problems, p => p.Code == "user_profile_root");
    }

    [Theory]
    [InlineData("")]
    [InlineData("HAS M")]
    [InlineData(@"HASM\x")]
    [InlineData("../HASM")]
    [InlineData(".HASM")]
    [InlineData("-HASM")]
    public void Invalid_service_names_are_refused(string name)
    {
        var res = Resolve(r => r with { ServiceName = name });
        Assert.Contains(res.Problems, p => p.Code == "service_name_invalid");
    }

    [Theory]
    [InlineData(@"NT AUTHORITY\SYSTEM", "service_account_too_broad")]
    [InlineData("LocalSystem", "service_account_too_broad")]
    [InlineData(@"BUILTIN\Administrators", "service_account_too_broad")]
    [InlineData(@"BUILTIN\Users", "service_account_too_broad")]
    [InlineData("Everyone", "service_account_too_broad")]
    [InlineData("plainname", "service_account_invalid")] // no domain part
    [InlineData(@"NT AUTHORITY\NetworkService", "service_account_too_broad")]
    [InlineData(@"NT SERVICE\TrustedInstaller", "service_account_too_broad")]
    [InlineData(@"CORP\Domain Users", "service_account_too_broad")]
    [InlineData(@"NT SERVICE\Other", "service_account_name_mismatch")]
    [InlineData(@"CORP\a\b", "service_account_invalid")]
    [InlineData(@"CORP\x[y", "service_account_invalid")]
    [InlineData("user@corp.example", "service_account_invalid")]
    [InlineData("CORP\\bad\nname", "service_account_invalid")]
    public void Service_accounts_that_are_broad_or_malformed_are_refused(string account, string code)
    {
        var res = Resolve(r => r with { ServiceAccount = account });
        Assert.Contains(res.Problems, p => p.Code == code && p.Subject == "service_account");
    }

    [Theory]
    [InlineData("S-1-1-0", "service_account_too_broad")]
    [InlineData("S-1-5-18", "service_account_too_broad")]
    [InlineData("not-a-sid", "service_account_sid_invalid")]
    public void Service_account_sid_must_be_a_specific_sid(string sid, string code)
    {
        var res = Resolve(r => r with { ServiceAccount = @"CORP\svc", ServiceAccountSid = sid });
        Assert.Contains(res.Problems, p => p.Code == code);
    }

    [Fact]
    public void Reparse_point_facts_refuse_ancestors_roots_and_inside_paths()
    {
        Assert.Contains(Resolve(r => r with { ReparsePointPaths = [@"C:\ProgramData"] }).Problems, p => p.Code == "reparse_point_ancestor");
        Assert.Contains(Resolve(r => r with { ReparsePointPaths = [@"c:\programdata\hasm"] }).Problems, p => p.Code == "reparse_point_ancestor");
        Assert.Contains(Resolve(r => r with { ReparsePointPaths = [@"C:\Program Files\HASM"] }).Problems, p => p.Code == "reparse_point_ancestor");
        Assert.Contains(Resolve(r => r with { ReparsePointPaths = [@"C:\ProgramData\HASM\secrets"] }).Problems, p => p.Code == "reparse_point_inside");
        Assert.Contains(Resolve(r => r with { ReparsePointPaths = ["not a path"] }).Problems, p => p.Subject == "reparse_point");
        Assert.True(Resolve(r => r with { ReparsePointPaths = [@"C:\Unrelated\Junction", @"D:\Other"] }).Ok);
        Assert.True(Resolve(r => r with { ReparsePointPaths = [] }).Ok);
    }

    [Fact]
    public void Invalid_program_files_base_is_refused_not_ignored()
    {
        var res = Resolve(r => r with { ProgramFilesBases = [@"C:\Program Files", @"..\x"] });
        Assert.Contains(res.Problems, p => p.Code.StartsWith("program_files_base_", StringComparison.Ordinal));
    }

    [Fact]
    public void Resolution_is_deterministic_and_problems_ordered()
    {
        var a = Resolve(r => r with { DataRoot = @"C:\Windows", ProgramRoot = "x", ServiceName = "" });
        var b = Resolve(r => r with { DataRoot = @"C:\Windows", ProgramRoot = "x", ServiceName = "" });
        Assert.Equal(a.Problems, b.Problems);
        Assert.Equal(a.Problems.OrderBy(p => p.Subject, StringComparer.Ordinal).ThenBy(p => p.Code, StringComparer.Ordinal), a.Problems);
    }

    [Fact]
    public void PathOf_covers_every_area_with_distinct_paths()
    {
        var l = Resolve().Layout!;
        var paths = InstallLayout.Areas.Select(l.PathOf).ToList();
        Assert.Equal(5, paths.Count);
        Assert.Equal(5, paths.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(paths.Skip(1), p => WindowsPathRules.IsSameOrUnder(l.ProgramRoot, p));
    }
}
