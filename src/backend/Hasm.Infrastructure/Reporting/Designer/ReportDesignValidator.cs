using System.Globalization;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Reporting.Designer;

public sealed record DesignIssue(string Field, string Code);

/// <summary>An output column after validation: base column or formula, its type and currency domain, the effective titles.</summary>
public sealed record DesignOutputColumn(string Key, ReportColumnType Type, string? Domain, string TitleAr, string TitleEn, bool Subtotal, int Width, bool IsFormula);

/// <summary>A formula in evaluation order (definition order, each may use only earlier ones).</summary>
public sealed record DesignFormulaStep(string Name, FormulaNode Ast, ReportColumnType Type, string? Domain);

/// <summary>A design that passed every check against its base definition, ready for the engine.</summary>
public sealed record ValidatedDesign(ReportDesignBody Body, ReportDefinition Definition, IReadOnlyList<DesignOutputColumn> Columns, IReadOnlyList<DesignFormulaStep> Formulas, IReadOnlyList<string> GroupBy, IReadOnlyList<DesignSort> Sort);

/// <summary>Filter values of a design or a run. Allowed names are exactly the base definition's <see cref="ReportDefinition.Parameters"/>; each value is validated by the parameter's kind, like the report endpoints do.</summary>
public static class DesignFilters
{
    private static readonly Regex DocType = new("^[a-z0-9_]{1,40}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static bool ValidValue(string kind, string value) => kind switch
    {
        "date" => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        "bool" => bool.TryParse(value, out _),
        "fiscal_year" or "fiscal_period" or "branch" or "cost_center" or "account" or "cash_account" => Guid.TryParseExact(value, "D", out var g) && g != Guid.Empty,
        "comparison" => value is "none" or "previous_period" or "previous_year",
        "mapping_version" => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v > 0,
        "doc_type" => DocType.IsMatch(value),
        _ => false,
    };

    /// <summary>Unknown names and malformed values; with <paramref name="requireComplete"/> also the missing required parameters (a run needs every required one, a saved design need not).</summary>
    public static List<DesignIssue> Validate(ReportDefinition def, IReadOnlyDictionary<string, string>? filters, bool requireComplete)
    {
        var issues = new List<DesignIssue>();
        filters ??= new Dictionary<string, string>();
        foreach (var (name, value) in filters)
        {
            var p = def.Parameters.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.Ordinal));
            if (p is null) issues.Add(new($"filters.{name}", "design_unknown_filter"));
            else if (value is null || value.Length > 64 || !ValidValue(p.Kind, value)) issues.Add(new($"filters.{name}", "design_invalid_filter"));
        }
        if (requireComplete)
            foreach (var p in def.Parameters.Where(p => p.Required && !filters.ContainsKey(p.Name))) issues.Add(new($"filters.{p.Name}", "design_filter_required"));
        return issues;
    }
}

/// <summary>
/// Currency domain of a money column. <c>base</c> amounts are in the company's base currency (always combinable); <c>row:currency</c> amounts are in the row's own currency (the base report's <c>currency</c> column) and are
/// never added or compared across different currencies: aggregates and subtotals of such a column need ONE currency per group.
/// </summary>
public static class DesignMoneyDomains
{
    public static string For(string definitionId, string columnKey) => (definitionId, columnKey) switch
    {
        (ReportDefinitions.GeneralLedger or ReportDefinitions.CashMovement, "debit" or "credit") => "row:currency",
        (OperationalReportDocuments.TaxReportId, "base" or "amount") => "row:currency",
        _ => "base",
    };

    public static string? CurrencyColumn(string domain) => domain.StartsWith("row:", StringComparison.Ordinal) ? domain[4..] : null;
}

/// <summary>
/// Validates a design body against its base definition: the allow-list is exactly <see cref="ReportDefinition.Columns"/> and <see cref="ReportDefinition.Parameters"/>; formulas are parsed and type-checked; grouping, sorting and the chart
/// may only name output columns. Used at save AND at every run (a stored design is never trusted).
/// </summary>
public static class ReportDesignValidator
{
    public const int MaxColumns = 40, MaxFormulas = 10, MaxGroupBy = 3, MaxSort = 4, MaxSeries = 4;
    private static readonly Regex FormulaName = new("^[a-z][A-Za-z0-9_]{0,39}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>A title or name: 1..120 characters, no control or format (bidi) characters.</summary>
    public static bool CleanText(string? text, int max = 120, bool required = true)
    {
        if (string.IsNullOrWhiteSpace(text)) return !required;
        if (text.Length > max || text != text.Trim()) return false;
        foreach (var c in text)
        {
            var cat = char.GetUnicodeCategory(c);
            if (cat is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) return false;
        }
        return true;
    }

    private static bool Plain(ReportColumnType t) => t is ReportColumnType.Text or ReportColumnType.Code or ReportColumnType.Date or ReportColumnType.Boolean or ReportColumnType.Integer;
    private static bool Numeric(ReportColumnType t) => t is ReportColumnType.Money or ReportColumnType.Integer or ReportColumnType.Percent or ReportColumnType.Rate or ReportColumnType.Exact;
    private static bool Additive(ReportColumnType t) => t is ReportColumnType.Money or ReportColumnType.Integer or ReportColumnType.Exact;

    /// <summary>The numeric symbols formulas may use: the numeric base columns of the definition.</summary>
    public static Dictionary<string, FormulaSymbol> BaseSymbols(ReportDefinition def)
    {
        var d = new Dictionary<string, FormulaSymbol>(StringComparer.Ordinal);
        foreach (var c in def.Columns.Where(c => Numeric(c.Type))) d[c.Key] = new FormulaSymbol(c.Type, c.Type == ReportColumnType.Money ? DesignMoneyDomains.For(def.Id, c.Key) : null);
        return d;
    }

    /// <summary>Validates a design; <paramref name="checkedDesign"/> is set only when the list of issues is empty.</summary>
    public static List<DesignIssue> Validate(ReportDesignBody? body, out ValidatedDesign? checkedDesign)
    {
        var issues = new List<DesignIssue>();
        var outCols = new Dictionary<string, (ReportColumnType, string?, FormulaNode?)>(StringComparer.Ordinal);
        checkedDesign = null;
        ReportDefinition? def;
        if (body is null) { issues.Add(new("body", "design_invalid_json")); return issues; }
        if (body.SchemaVersion != ReportDesignCodec.CurrentSchemaVersion) issues.Add(new("schemaVersion", "design_unsupported_schema"));
        if (!CleanText(body.NameAr)) issues.Add(new("nameAr", "design_invalid_name"));
        if (!CleanText(body.NameEn)) issues.Add(new("nameEn", "design_invalid_name"));
        def = OperationalReportDefinitions.Find(body.BaseDefinitionId);
        if (def is null || !string.Equals(def.Id, body.BaseDefinitionId, StringComparison.Ordinal)) { def = null; issues.Add(new("baseDefinitionId", "design_unknown_base_report")); return issues; }
        issues.AddRange(DesignFilters.Validate(def, body.Filters, false));

        var baseCols = def.Columns.ToDictionary(c => c.Key, StringComparer.Ordinal);
        var symbols = BaseSymbols(def);
        var formulaOutputs = new Dictionary<string, (ReportColumnType Type, string? Domain, FormulaNode Ast)>(StringComparer.Ordinal);

        var formulas = body.Formulas ?? [];
        if (formulas.Count > MaxFormulas) issues.Add(new("formulas", "design_too_many_formulas"));
        // M-RPT-06: the B2 dependency analysis names a reference cycle (self reference included) as formula_cycle instead of the per-formula unknown-reference refusal. It only DIAGNOSES: the grammar is unchanged
        // (a formula may use base columns and EARLIER formulas only, so a forward but acyclic reference is still refused below) and the node/depth budget stays the parser's own.
        if (formulas.Count <= MaxFormulas && CycleSubject(formulas) is { } cyc) { issues.Add(new($"formulas[{cyc}].expression", FormulaAnalyzer.Cycle)); return issues; }
        for (var i = 0; i < Math.Min(formulas.Count, MaxFormulas); i++)
        {
            var f = formulas[i]; var at = $"formulas[{i}]";
            if (f is null) { issues.Add(new(at, "design_invalid_json")); continue; }
            if (f.Name is null || !FormulaName.IsMatch(f.Name) || baseCols.ContainsKey(f.Name) || symbols.ContainsKey(f.Name)) { issues.Add(new($"{at}.name", "design_invalid_formula_name")); continue; }
            if (!CleanText(f.TitleAr) || !CleanText(f.TitleEn)) issues.Add(new($"{at}.title", "design_invalid_name"));
            if (!FormulaParser.TryParse(f.Expression, out var ast, out var perr)) { issues.Add(new($"{at}.expression", perr!.Code)); continue; }
            if (!FormulaTypeChecker.TryCheck(ast!, symbols, out var ft, out var terr)) { issues.Add(new($"{at}.expression", terr!.Code)); continue; }
            symbols[f.Name] = new FormulaSymbol(ft!.Type!.Value, ft.Type == ReportColumnType.Money ? ft.MoneyDomain : null);
            formulaOutputs[f.Name] = (ft.Type!.Value, ft.MoneyDomain, ast!);
        }

        var cols = body.Columns ?? [];
        if (cols.Count is 0 or > MaxColumns) issues.Add(new("columns", cols.Count == 0 ? "design_no_columns" : "design_too_many_columns"));
        for (var i = 0; i < Math.Min(cols.Count, MaxColumns); i++)
        {
            var c = cols[i]; var at = $"columns[{i}]";
            if (c?.Key is null) { issues.Add(new(at, "design_invalid_json")); continue; }
            if (outCols.ContainsKey(c.Key)) { issues.Add(new($"{at}.key", "design_duplicate_column")); continue; }
            ReportColumnType type; string? domain = null; FormulaNode? ast = null;
            if (baseCols.TryGetValue(c.Key, out var bc)) { type = bc.Type; if (type == ReportColumnType.Money) domain = DesignMoneyDomains.For(def.Id, c.Key); }
            else if (formulaOutputs.TryGetValue(c.Key, out var fo)) { type = fo.Type; domain = fo.Domain; ast = fo.Ast; }
            else { issues.Add(new($"{at}.key", "design_unknown_column")); continue; }
            if (!CleanText(c.TitleAr, 120, false) || !CleanText(c.TitleEn, 120, false)) issues.Add(new($"{at}.title", "design_invalid_name"));
            if (c.Subtotal && !Additive(type)) issues.Add(new($"{at}.subtotal", "design_subtotal_not_additive"));
            outCols[c.Key] = (type, domain, ast);
        }
        // a formula that is not selected is still computed only when it is an output column: unused formulas are refused (nothing is hidden in a design)
        foreach (var name in formulaOutputs.Keys.Where(n => !outCols.ContainsKey(n) && !UsedByOtherFormula(n, formulaOutputs))) issues.Add(new($"formulas.{name}", "design_unused_formula"));

        var groupBy = body.GroupBy ?? [];
        if (groupBy.Count > MaxGroupBy) issues.Add(new("groupBy", "design_too_many_groups"));
        if (groupBy.Distinct(StringComparer.Ordinal).Count() != groupBy.Count) issues.Add(new("groupBy", "design_duplicate_group"));
        foreach (var g in groupBy.Take(MaxGroupBy))
            if (g is null || !baseCols.TryGetValue(g, out var gc) || !Plain(gc.Type)) issues.Add(new("groupBy", "design_invalid_group_column"));

        var sort = body.Sort ?? [];
        if (sort.Count > MaxSort) issues.Add(new("sort", "design_too_many_sorts"));
        if (sort.Where(s => s is not null).Select(s => s.Key).Distinct(StringComparer.Ordinal).Count() != sort.Count(s => s is not null)) issues.Add(new("sort", "design_duplicate_sort"));
        foreach (var s in sort.Take(MaxSort))
            if (s?.Key is null || (!outCols.ContainsKey(s.Key) && !baseCols.ContainsKey(s.Key))) issues.Add(new("sort", "design_unknown_column"));

        if (body.Chart is { } ch)
        {
            if (ch.Type is not ("bar" or "line" or "pie")) issues.Add(new("chart.type", "design_invalid_chart"));
            if (ch.Series is null || ch.Series.Count is 0 or > MaxSeries || (ch.Type == "pie" && ch.Series.Count != 1) || ch.Series.Distinct(StringComparer.Ordinal).Count() != ch.Series.Count) issues.Add(new("chart.series", "design_invalid_chart"));
            else
                foreach (var s in ch.Series)
                {
                    if (s is null || !outCols.TryGetValue(s, out var oc) || !Numeric(oc.Item1)) issues.Add(new("chart.series", "design_invalid_chart"));
                    else if (groupBy.Count > 0 && cols.FirstOrDefault(c => c?.Key == s) is { Subtotal: false }) issues.Add(new("chart.series", "design_chart_series_needs_subtotal"));
                }
            if (ch.Category is null || !outCols.TryGetValue(ch.Category, out var cat) || cat.Item1 is not (ReportColumnType.Text or ReportColumnType.Code or ReportColumnType.Date or ReportColumnType.Boolean)) issues.Add(new("chart.category", "design_invalid_chart"));
            else if (groupBy.Count > 0 && !string.Equals(groupBy[0], ch.Category, StringComparison.Ordinal)) issues.Add(new("chart.category", "design_chart_category_must_be_first_group"));
            if (!CleanText(ch.TitleAr, 120, false) || !CleanText(ch.TitleEn, 120, false)) issues.Add(new("chart.title", "design_invalid_name"));
        }
        if (issues.Count > 0) return issues;
        var outputs = cols.Select(c =>
        {
            var o = outCols[c.Key];
            var src = baseCols.GetValueOrDefault(c.Key);
            return new DesignOutputColumn(c.Key, o.Item1, o.Item2, c.TitleAr ?? src?.TitleAr ?? formulas.First(f => f.Name == c.Key).TitleAr, c.TitleEn ?? src?.TitleEn ?? formulas.First(f => f.Name == c.Key).TitleEn,
                c.Subtotal, src?.Width ?? 14, src is null);
        }).ToList();
        var order = formulas.Select(f => new DesignFormulaStep(f.Name, formulaOutputs[f.Name].Ast, formulaOutputs[f.Name].Type, formulaOutputs[f.Name].Domain)).ToList();
        checkedDesign = new ValidatedDesign(body, def, outputs, order, groupBy, sort);
        return issues;
    }

    /// <summary>The index of a formula that sits on a reference cycle, or null. Formulas that do not parse, have no usable name or repeat a name are left to the per-formula checks.</summary>
    private static int? CycleSubject(IReadOnlyList<DesignFormula> formulas)
    {
        var decls = new List<FormulaDeclaration>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in formulas)
        {
            if (f?.Name is null || !FormulaName.IsMatch(f.Name) || !seen.Add(f.Name)) continue;
            if (FormulaParser.TryParse(f.Expression, out var ast, out _) && ast is not null) decls.Add(new FormulaDeclaration(f.Name, ast));
        }
        var a = FormulaAnalyzer.Analyze(decls);
        if (a.Ok || a.Code != FormulaAnalyzer.Cycle) return null;
        for (var i = 0; i < formulas.Count; i++) if (formulas[i]?.Name == a.Subject) return i;
        return null;
    }

    private static bool UsedByOtherFormula(string name, Dictionary<string, (ReportColumnType Type, string? Domain, FormulaNode Ast)> all) =>
        all.Any(o => o.Key != name && FormulaParser.References(o.Value.Ast).Contains(name));
}
