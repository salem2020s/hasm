using System.Text;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 4.6 S2 P4: <c>Hasm.Admin</c> prints the message of the configuration and grant exceptions verbatim on stderr
/// (<c>Console.Error.WriteLine(ex.Message)</c>). Those messages must be built from constant text only: string literals plus
/// interpolation holes that are compile-time names (section and key names, limits, <c>nameof</c>), never a configured value,
/// a password, a connection string or a path. This source scan fails as soon as a throw site or an <c>errors.Add</c> feeding one
/// interpolates anything outside the reviewed allow-list below.
/// </summary>
public class AdminPrintedMessageSourceScanTests
{
    private static readonly string[] ExceptionTypes =
        ["AuditConfigurationException", "DatabaseConfigurationException", "AuthConfigurationException", "SystemRuntimeGrantException", "CompanyRuntimeProvisioningException"];

    // Reviewed identifiers that may appear outside string literals in a printed message. Each is a constant or a code name:
    // SectionName/HasmDatabaseOptions: configuration section names; name/key: always passed as nameof(...) by their callers
    // (AuthOptions.Range and AuthOptions.Int); min/max/MaxCompanyMaxPoolSize/MaxUnanchoredLimit: numeric limits; e: the fixed
    // reason text of PhysicalIdentifier.IsValid; Format/errors/string/Join: joining the error list (its errors.Add sites are scanned
    // too); restored: chooses between two literals; code: the fixed result code of the system grant check (and the code
    // constants of CompanyRuntimeProvisioningException); violations: privilege descriptions built by CompanyRuntimePrivileges from
    // catalog object names (no values, no credentials).
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        "SectionName", "HasmDatabaseOptions", "name", "key", "min", "max", "MaxCompanyMaxPoolSize", "MaxUnanchoredLimit", "e",
        "Format", "errors", "string", "Join", "restored", "code", "violations", "CompanyRuntimeProvisioningException",
        "NotReady", "RoleUnsafe", "CredentialInstallFailed", "SchemaUnmigrated", "RolePrivilegeRequired", "PrivilegeVerificationFailed", "LoginVerificationFailed",
    };

    private static string Root()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "src", "backend", "Hasm.slnx"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        return root!;
    }

    /// <summary>Returns the argument text of every call that starts with one of <paramref name="starts"/> in <paramref name="source"/>.</summary>
    internal static List<string> Arguments(string source, IEnumerable<string> starts)
    {
        var found = new List<string>();
        foreach (var start in starts)
            for (var at = source.IndexOf(start, StringComparison.Ordinal); at >= 0; at = source.IndexOf(start, at + 1, StringComparison.Ordinal))
            {
                var i = at + start.Length;
                found.Add(Code(source, ref i, ')'));
            }
        return found;
    }

    /// <summary>
    /// Collects the code of an expression up to the unbalanced <paramref name="stop"/> character. Ordinary string and character literals
    /// are dropped; the holes of interpolated strings are collected as code (recursively, so nested literals in a hole are dropped too).
    /// </summary>
    private static string Code(string s, ref int i, char stop)
    {
        var sb = new StringBuilder();
        var depth = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '$' && i + 1 < s.Length && s[i + 1] == '"') { i += 2; sb.Append(' ').Append(Interpolated(s, ref i)).Append(' '); continue; }
            if (c == '"') { i++; while (i < s.Length && s[i] != '"') { if (s[i] == '\\') i++; i++; } i++; sb.Append(' '); continue; }
            if (c == '\'') { i++; while (i < s.Length && s[i] != '\'') { if (s[i] == '\\') i++; i++; } i++; sb.Append(' '); continue; }
            if (c is '(' or '{' or '[') depth++;
            if (c is ')' or '}' or ']')
            {
                if (depth == 0 && c == stop) { i++; return sb.ToString(); }
                depth--;
            }
            sb.Append(c); i++;
        }
        throw new InvalidOperationException("unbalanced expression");
    }

    private static string Interpolated(string s, ref int i)
    {
        var holes = new StringBuilder();
        while (i < s.Length && s[i] != '"')
        {
            if (s[i] == '\\') { i += 2; continue; }
            if (s[i] == '{' && i + 1 < s.Length && s[i + 1] == '{') { i += 2; continue; }
            if (s[i] == '{') { i++; holes.Append(' ').Append(Code(s, ref i, '}')).Append(' '); continue; }
            i++;
        }
        i++;
        return holes.ToString();
    }

    internal static IEnumerable<string> Disallowed(string argument)
    {
        var code = Regex.Replace(argument, @"nameof\s*\(\s*[\w.]+\s*\)", " ");
        // format specifiers of holes (":0000") are dropped with the literal text; identifiers that remain must be reviewed names.
        return Regex.Matches(code, @"[A-Za-z_][A-Za-z0-9_]*").Select(m => m.Value).Where(id => !Allowed.Contains(id)).Distinct();
    }

    [Fact]
    public void Printed_configuration_and_grant_exception_messages_are_constant_text()
    {
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(Path.Combine(Root(), "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains(sep + "obj" + sep) && !p.Contains(sep + "bin" + sep)).ToList();
        var starts = ExceptionTypes.Select(t => "new " + t + "(").ToArray();
        var sites = 0;
        var problems = new List<string>();
        foreach (var f in files)
        {
            var text = File.ReadAllText(f);
            var args = Arguments(text, starts);
            if (args.Count == 0) continue;
            // An exception built from an error list: every errors.Add in that file feeds the printed message as well.
            if (args.Any(a => Regex.IsMatch(a, @"\berrors\b"))) args.AddRange(Arguments(text, ["errors.Add("]));
            foreach (var a in args)
            {
                sites++;
                foreach (var bad in Disallowed(a)) problems.Add($"{Path.GetFileName(f)}: '{bad}' in ({a.Trim()})");
            }
        }
        Assert.True(sites >= 40, $"the scan must see the known throw and errors.Add sites (saw {sites})");
        Assert.Empty(problems);
    }

    [Theory]
    [InlineData("new DatabaseConfigurationException($\"Invalid: {Password} is wrong\")", "Password")]
    [InlineData("new AuthConfigurationException(\"Invalid: \" + configuredValue)", "configuredValue")]
    [InlineData("new AuditConfigurationException($\"{SectionName}:KeyDirectory {string.Join(\", \", paths)} missing\")", "paths")]
    public void The_scanner_flags_a_value_in_a_printed_message(string snippet, string expected)
    {
        var args = Arguments(snippet, ExceptionTypes.Select(t => "new " + t + "("));
        Assert.Single(args);
        Assert.Contains(expected, Disallowed(args[0]));
    }

    [Fact]
    public void The_scanner_accepts_constant_names_and_nameof()
        => Assert.Empty(Disallowed(Arguments("new AuthConfigurationException($\"{SectionName}:{nameof(Foo.Bar)} must be between {min} and {max}.\")", ["new AuthConfigurationException("])[0]));
}
