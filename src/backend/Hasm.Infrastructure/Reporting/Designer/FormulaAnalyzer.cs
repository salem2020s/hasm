namespace Hasm.Infrastructure.Reporting.Designer;

public sealed record FormulaDeclaration(string Name, FormulaNode Node);

public sealed record FormulaAnalysis(bool Ok, string? Code, string? Subject, IReadOnlyList<string> EvaluationOrder, IReadOnlyDictionary<string, IReadOnlyList<string>> References, IReadOnlyList<string> ExternalNames);

/// <summary>
/// B2-RPT-5 (ROADMAP 3.25 formulas): pure analysis over the existing formula AST. Reports referenced names, a topological evaluation order (ties by ordinal name), cycles (self reference included) and the node/depth budget
/// (<see cref="FormulaLimits"/>). Formulas are processed in name order, so order and refusal never depend on declaration order. No I/O.
/// </summary>
public static class FormulaAnalyzer
{
    public const string Cycle = "formula_cycle";
    public const string DuplicateName = "formula_duplicate_name";
    public const string TooComplex = "formula_too_complex";
    public const string TooDeep = "formula_too_deep";

    private static IEnumerable<FormulaNode> Children(FormulaNode n) => n switch
    {
        FormulaNegate g => [g.Operand],
        FormulaBinary b => [b.Left, b.Right],
        FormulaCall c => c.Args,
        FormulaCompare p => [p.Left, p.Right],
        FormulaIf f => [f.Condition, f.Then, f.Else],
        _ => [],
    };

    public static int NodeCount(FormulaNode n) => 1 + Children(n).Sum(NodeCount);
    public static int Depth(FormulaNode n) => 1 + (Children(n).Select(Depth).DefaultIfEmpty(0).Max());

    public static FormulaAnalysis Analyze(IEnumerable<FormulaDeclaration> declarations)
    {
        ArgumentNullException.ThrowIfNull(declarations);
        var list = declarations.OrderBy(d => d.Name, StringComparer.Ordinal).ToList();
        FormulaAnalysis No(string code, string subject) => new(false, code, subject, [], new Dictionary<string, IReadOnlyList<string>>(), []);
        for (var i = 1; i < list.Count; i++) if (list[i].Name == list[i - 1].Name) return No(DuplicateName, list[i].Name);
        foreach (var d in list)
        {
            if (NodeCount(d.Node) > FormulaLimits.MaxNodes) return No(TooComplex, d.Name);
            if (Depth(d.Node) > FormulaLimits.MaxDepth) return No(TooDeep, d.Name);
        }
        var names = list.Select(d => d.Name).ToHashSet(StringComparer.Ordinal);
        var refs = list.ToDictionary(d => d.Name, d => (IReadOnlyList<string>)FormulaParser.References(d.Node).Order(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
        var deps = list.ToDictionary(d => d.Name, d => refs[d.Name].Where(names.Contains).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        var external = refs.Values.SelectMany(x => x).Where(r => !names.Contains(r)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        var order = new List<string>(); var done = new HashSet<string>(StringComparer.Ordinal);
        while (done.Count < list.Count)
        {
            var next = list.Select(d => d.Name).Where(n => !done.Contains(n) && deps[n].All(done.Contains)).FirstOrDefault();
            if (next is null)
            {
                var remaining = list.Select(d => d.Name).Where(n => !done.Contains(n)).ToList();
                var onCycle = remaining.Where(n => Reaches(n, n, deps, done)).Order(StringComparer.Ordinal).First();
                return No(Cycle, onCycle);
            }
            order.Add(next); done.Add(next);
        }
        return new(true, null, null, order, refs, external);
    }

    private static bool Reaches(string from, string target, Dictionary<string, HashSet<string>> deps, HashSet<string> done)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal); var stack = new Stack<string>(deps[from].Where(x => !done.Contains(x)));
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n == target) return true;
            if (seen.Add(n)) foreach (var m in deps[n].Where(x => !done.Contains(x))) stack.Push(m);
        }
        return false;
    }

    /// <summary>Parses then analyzes; a parse refusal returns the parser's own stable code with the formula name as subject.</summary>
    public static FormulaAnalysis AnalyzeText(IEnumerable<(string Name, string Expression)> formulas)
    {
        ArgumentNullException.ThrowIfNull(formulas);
        var decls = new List<FormulaDeclaration>();
        foreach (var (name, expr) in formulas.OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            if (!FormulaParser.TryParse(expr, out var node, out var err)) return new(false, err!.Code, name, [], new Dictionary<string, IReadOnlyList<string>>(), []);
            decls.Add(new(name, node!));
        }
        return Analyze(decls);
    }
}
