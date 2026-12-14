using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// LW-M15 reference-document parser. Reads the machine-checked route rows of a docs/api-reference file:
/// | METHOD | /path | permission | success | errors | notes |
/// A row is a route row when its first cell, stripped of backticks and blanks, equals an HTTP method in any case. It must then be exactly
/// six cells, the method must be upper case, the path must start with "/" and no cell may be unterminated. A malformed route row throws
/// <see cref="ReferenceDocFormatException"/> naming file and line. A literal pipe inside a cell is written "\|".
/// (The same logic exists in tests/integration/Hasm.Api.Tests/Lw15/ReferenceDocParser.cs; the two test projects cannot share a source file.)
/// </summary>
public static class ReferenceDocParser
{
    public sealed record RouteRow(string File, int Line, string Method, string Path, IReadOnlyList<string> Permissions, string Success, string Errors, string Notes)
    {
        public string Key => $"{Method} {Normalise(Path)}";
    }

    private static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];
    private static readonly Regex PermissionCode = new(@"`([a-z][a-z0-9_]*(?:\.[a-z][a-z0-9_]*)+)`", RegexOptions.Compiled);

    /// <summary>Route-pattern normal form: a single leading slash, no trailing slash, constraints removed ({id:guid} becomes {id}), lower case.</summary>
    public static string Normalise(string path)
    {
        var p = Regex.Replace(path.Trim(), @"\{([^}:?*]+)[^}]*\}", "{$1}");
        p = "/" + p.TrimStart('/');
        if (p.Length > 1) p = p.TrimEnd('/');
        return p.ToLowerInvariant();
    }

    public static IReadOnlyList<string> SplitCells(string line)
    {
        var t = line.Trim();
        if (!t.StartsWith('|')) throw new FormatException("not a table row");
        var cells = new List<string>();
        var sb = new System.Text.StringBuilder();
        for (var i = 1; i < t.Length; i++)
        {
            var c = t[i];
            if (c == '\\' && i + 1 < t.Length && t[i + 1] == '|') { sb.Append('|'); i++; continue; }
            if (c == '|') { cells.Add(sb.ToString().Trim()); sb.Clear(); continue; }
            sb.Append(c);
        }
        if (sb.ToString().Trim().Length > 0) throw new FormatException("row does not end with a pipe");
        return cells;
    }

    public static IReadOnlyList<RouteRow> Parse(string fileName, string content)
    {
        var rows = new List<RouteRow>();
        var lines = content.Replace("\r\n", "\n").Split('\n');
        for (var n = 0; n < lines.Length; n++)
        {
            var line = lines[n];
            if (!line.TrimStart().StartsWith('|')) continue;
            IReadOnlyList<string> cells;
            try { cells = SplitCells(line); }
            catch (FormatException e) { throw new ReferenceDocFormatException($"{fileName}:{n + 1}: {e.Message}"); }
            if (cells.Count == 0) continue;
            var first = cells[0].Replace("`", "").Trim();
            if (!Methods.Contains(first, StringComparer.OrdinalIgnoreCase)) continue;   // header, separator, other tables
            if (!Methods.Contains(first, StringComparer.Ordinal)) throw new ReferenceDocFormatException($"{fileName}:{n + 1}: method '{first}' must be upper case");
            if (cells.Count != 6) throw new ReferenceDocFormatException($"{fileName}:{n + 1}: expected 6 cells, found {cells.Count}");
            var path = cells[1].Replace("`", "").Trim();
            if (!path.StartsWith('/')) throw new ReferenceDocFormatException($"{fileName}:{n + 1}: path '{path}' must start with '/'");
            if (path.Any(char.IsWhiteSpace)) throw new ReferenceDocFormatException($"{fileName}:{n + 1}: path '{path}' contains whitespace");
            var perms = PermissionCode.Matches(cells[2]).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();
            rows.Add(new RouteRow(fileName, n + 1, first, path, perms, cells[3], cells[4], cells[5]));
        }
        return rows;
    }

    public static IReadOnlyList<string> Duplicates(IEnumerable<RouteRow> rows) =>
        rows.GroupBy(r => r.Key, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} ({string.Join(", ", g.Select(r => $"{r.File}:{r.Line}"))})").ToList();
}

public sealed class ReferenceDocFormatException(string message) : Exception(message);
