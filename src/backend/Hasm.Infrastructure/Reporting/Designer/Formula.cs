using System.Globalization;

namespace Hasm.Infrastructure.Reporting.Designer;

// ------------------------------------------------------------------------------------------------------------- AST

/// <summary>A node of the closed designer formula grammar. The grammar has no strings, no member access, no calls other than the listed functions, no assignment and no loops.</summary>
public abstract record FormulaNode;
public sealed record FormulaNumber(decimal Value) : FormulaNode;
public sealed record FormulaReference(string Name) : FormulaNode;
public sealed record FormulaNegate(FormulaNode Operand) : FormulaNode;
public sealed record FormulaBinary(char Op, FormulaNode Left, FormulaNode Right) : FormulaNode;
public sealed record FormulaCall(string Function, IReadOnlyList<FormulaNode> Args) : FormulaNode;
public sealed record FormulaCompare(string Op, FormulaNode Left, FormulaNode Right) : FormulaNode;
public sealed record FormulaIf(FormulaCompare Condition, FormulaNode Then, FormulaNode Else) : FormulaNode;

/// <summary>A formula refusal: a stable code the API returns as is (never an exception to the caller).</summary>
public sealed record FormulaError(string Code, string? Detail = null);

public static class FormulaLimits
{
    public const int MaxLength = 500;
    public const int MaxDepth = 16;
    public const int MaxNodes = 120;
    public const int MaxLiteralDigits = 28;
    public const int MaxRoundDigits = 10;
}

internal sealed class FormulaException(string code, string? detail = null) : Exception(code)
{
    public FormulaError Error { get; } = new(code, detail);
}

// ------------------------------------------------------------------------------------------------------------- parser

/// <summary>
/// Hand-written lexer and recursive-descent parser of the designer formula grammar:
/// <code>
/// compare := arith ('&lt;'|'&lt;='|'&gt;'|'&gt;='|'='|'!=') arith          (only inside if(...))
/// arith   := term (('+'|'-') term)*
/// term    := unary (('*'|'/') unary)*
/// unary   := '-' unary | primary
/// primary := number | name | name '(' args ')' | '(' arith ')'
/// </code>
/// Numbers are ASCII decimals only (at most 28 digits); names are ASCII letters, digits and underscore. Any other character (Unicode digits, bidi controls, quotes, semicolons) is refused. Limits: 500 characters,
/// depth 16, 120 nodes.
/// </summary>
public static class FormulaParser
{
    private enum T { Number, Name, Plus, Minus, Star, Slash, LParen, RParen, Comma, Lt, Le, Gt, Ge, Eq, Ne, End }
    private readonly record struct Tok(T Type, string Text);

    public static bool TryParse(string? text, out FormulaNode? node, out FormulaError? error)
    {
        node = null; error = null;
        try { node = new State(Lex(text)).ParseTop(); return true; }
        catch (FormulaException e) { error = e.Error; return false; }
    }

    private static List<Tok> Lex(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new FormulaException("formula_empty");
        if (text.Length > FormulaLimits.MaxLength) throw new FormulaException("formula_too_long");
        var list = new List<Tok>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c is ' ' or '\t') { i++; continue; }
            if (c is >= '0' and <= '9' or '.')
            {
                var start = i; var dot = false; var digits = 0;
                while (i < text.Length && (text[i] is >= '0' and <= '9' || text[i] == '.'))
                {
                    if (text[i] == '.') { if (dot) throw new FormulaException("formula_number_invalid"); dot = true; } else digits++;
                    i++;
                }
                var lit = text[start..i];
                if (digits == 0 || lit.EndsWith('.') || lit.StartsWith('.') || digits > FormulaLimits.MaxLiteralDigits) throw new FormulaException("formula_number_invalid");
                if (!decimal.TryParse(lit, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _)) throw new FormulaException("formula_number_invalid");
                list.Add(new Tok(T.Number, lit));
                continue;
            }
            if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_')
            {
                var start = i;
                while (i < text.Length && (text[i] is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) i++;
                if (i - start > 64) throw new FormulaException("formula_name_too_long");
                list.Add(new Tok(T.Name, text[start..i]));
                continue;
            }
            switch (c)
            {
                case '+': list.Add(new Tok(T.Plus, "+")); break;
                case '-': list.Add(new Tok(T.Minus, "-")); break;
                case '*': list.Add(new Tok(T.Star, "*")); break;
                case '/': list.Add(new Tok(T.Slash, "/")); break;
                case '(': list.Add(new Tok(T.LParen, "(")); break;
                case ')': list.Add(new Tok(T.RParen, ")")); break;
                case ',': list.Add(new Tok(T.Comma, ",")); break;
                case '=': list.Add(new Tok(T.Eq, "=")); break;
                case '<': if (i + 1 < text.Length && text[i + 1] == '=') { list.Add(new Tok(T.Le, "<=")); i++; } else list.Add(new Tok(T.Lt, "<")); break;
                case '>': if (i + 1 < text.Length && text[i + 1] == '=') { list.Add(new Tok(T.Ge, ">=")); i++; } else list.Add(new Tok(T.Gt, ">")); break;
                case '!': if (i + 1 < text.Length && text[i + 1] == '=') { list.Add(new Tok(T.Ne, "!=")); i++; break; } throw new FormulaException("formula_invalid_character");
                default: throw new FormulaException("formula_invalid_character");
            }
            i++;
        }
        list.Add(new Tok(T.End, ""));
        return list;
    }

    private sealed class State(List<Tok> toks)
    {
        private int pos;
        private int nodes;
        private Tok Cur => toks[pos];

        private void Count() { if (++nodes > FormulaLimits.MaxNodes) throw new FormulaException("formula_too_complex"); }

        public FormulaNode ParseTop()
        {
            var n = Arith(1);
            if (Cur.Type != T.End) throw new FormulaException("formula_syntax");
            return n;
        }

        private FormulaNode Arith(int depth)
        {
            if (depth > FormulaLimits.MaxDepth) throw new FormulaException("formula_too_deep");
            var left = Term(depth);
            while (Cur.Type is T.Plus or T.Minus)
            {
                var op = Cur.Type == T.Plus ? '+' : '-'; pos++; Count();
                left = new FormulaBinary(op, left, Term(depth));
            }
            return left;
        }

        private FormulaNode Term(int depth)
        {
            var left = Unary(depth);
            while (Cur.Type is T.Star or T.Slash)
            {
                var op = Cur.Type == T.Star ? '*' : '/'; pos++; Count();
                left = new FormulaBinary(op, left, Unary(depth));
            }
            return left;
        }

        private FormulaNode Unary(int depth)
        {
            if (depth > FormulaLimits.MaxDepth) throw new FormulaException("formula_too_deep");
            if (Cur.Type == T.Minus) { pos++; Count(); return new FormulaNegate(Unary(depth + 1)); }
            return Primary(depth);
        }

        private FormulaNode Primary(int depth)
        {
            var t = Cur;
            switch (t.Type)
            {
                case T.Number:
                    pos++; Count();
                    return new FormulaNumber(decimal.Parse(t.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture));
                case T.LParen:
                {
                    pos++;
                    var n = Arith(depth + 1);
                    if (Cur.Type != T.RParen) throw new FormulaException("formula_syntax");
                    pos++;
                    return n;
                }
                case T.Name:
                    pos++; Count();
                    if (Cur.Type != T.LParen) return new FormulaReference(t.Text);
                    pos++;
                    return Call(t.Text.ToLowerInvariant(), depth);
                default:
                    throw new FormulaException("formula_syntax");
            }
        }

        private FormulaNode Call(string fn, int depth)
        {
            if (fn == "if")
            {
                var l = Arith(depth + 1);
                var op = Cur.Type switch { T.Lt => "<", T.Le => "<=", T.Gt => ">", T.Ge => ">=", T.Eq => "=", T.Ne => "!=", _ => throw new FormulaException("formula_syntax") };
                pos++; Count();
                var r = Arith(depth + 1);
                Expect(T.Comma); var a = Arith(depth + 1); Expect(T.Comma); var b = Arith(depth + 1); Expect(T.RParen);
                return new FormulaIf(new FormulaCompare(op, l, r), a, b);
            }
            if (!Functions.Contains(fn)) throw new FormulaException("formula_unknown_function", fn);
            var args = new List<FormulaNode>();
            if (Cur.Type != T.RParen)
            {
                args.Add(Arith(depth + 1));
                while (Cur.Type == T.Comma) { pos++; if (args.Count >= 8) throw new FormulaException("formula_arity"); args.Add(Arith(depth + 1)); }
            }
            Expect(T.RParen);
            return new FormulaCall(fn, args);
        }

        private void Expect(T t) { if (Cur.Type != t) throw new FormulaException("formula_syntax"); pos++; }
    }

    private static readonly HashSet<string> Functions = new(StringComparer.Ordinal) { "round", "abs", "min", "max", "sum", "avg", "count" };
    internal static bool IsAggregate(FormulaCall c) => c.Function is "sum" or "avg" or "count" || (c.Function is "min" or "max" && c.Args.Count == 1);

    /// <summary>Every column or earlier-formula name the expression refers to.</summary>
    public static IReadOnlySet<string> References(FormulaNode n)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        void Walk(FormulaNode x)
        {
            switch (x)
            {
                case FormulaReference r: set.Add(r.Name); break;
                case FormulaNegate g: Walk(g.Operand); break;
                case FormulaBinary b: Walk(b.Left); Walk(b.Right); break;
                case FormulaCall c: foreach (var a in c.Args) Walk(a); break;
                case FormulaCompare p: Walk(p.Left); Walk(p.Right); break;
                case FormulaIf f: Walk(f.Condition); Walk(f.Then); Walk(f.Else); break;
            }
        }
        Walk(n);
        return set;
    }
}

// ------------------------------------------------------------------------------------------------------------- type checker

/// <summary>What a name means to the type checker: its column type and, for money, the currency domain (<c>base</c>, or <c>row:&lt;currencyColumn&gt;</c> for amounts in the row's own currency).</summary>
public sealed record FormulaSymbol(ReportColumnType Type, string? MoneyDomain);

/// <summary>The checked type of an expression. <c>Type</c> is null for a pure literal (it adapts to the other operand).</summary>
public sealed record FormulaType(ReportColumnType? Type, string? MoneyDomain, bool Aggregated);

/// <summary>
/// Type rules (no cross-currency arithmetic, ever): money combines only with money of the SAME currency domain (+ - comparison, min, max) or with a non-money factor (* /); money times money is refused; money divided by money
/// of one domain is a plain number (Exact); text, code, date and boolean columns cannot be used. Integer divided by integer is Exact. The result type is the column type the engine gives the formula column.
/// </summary>
public static class FormulaTypeChecker
{
    private static bool Numeric(ReportColumnType t) => t is ReportColumnType.Money or ReportColumnType.Integer or ReportColumnType.Percent or ReportColumnType.Rate or ReportColumnType.Exact;

    public static bool TryCheck(FormulaNode node, IReadOnlyDictionary<string, FormulaSymbol> symbols, out FormulaType? type, out FormulaError? error)
    {
        type = null; error = null;
        try { type = Check(node, symbols, false); if (type.Type is null) type = type with { Type = ReportColumnType.Exact }; return true; }
        catch (FormulaException e) { error = e.Error; return false; }
    }

    private static FormulaType Unify(FormulaType a, FormulaType b)
    {
        if (a.Type is null) return b with { Aggregated = a.Aggregated || b.Aggregated };
        if (b.Type is null) return a with { Aggregated = a.Aggregated || b.Aggregated };
        if (a.Type != b.Type) throw new FormulaException("formula_type", $"{a.Type}/{b.Type}");
        if (a.Type == ReportColumnType.Money && a.MoneyDomain != b.MoneyDomain) throw new FormulaException("formula_mixed_currency");
        return a with { Aggregated = a.Aggregated || b.Aggregated };
    }

    private static FormulaType Check(FormulaNode n, IReadOnlyDictionary<string, FormulaSymbol> sym, bool insideAggregate)
    {
        switch (n)
        {
            case FormulaNumber: return new FormulaType(null, null, false);
            case FormulaReference r:
                if (!sym.TryGetValue(r.Name, out var s)) throw new FormulaException("formula_unknown_reference", r.Name);
                if (!Numeric(s.Type)) throw new FormulaException("formula_type", r.Name);
                return new FormulaType(s.Type, s.Type == ReportColumnType.Money ? s.MoneyDomain : null, false);
            case FormulaNegate g: return Check(g.Operand, sym, insideAggregate);
            case FormulaBinary b:
            {
                var l = Check(b.Left, sym, insideAggregate); var rt = Check(b.Right, sym, insideAggregate);
                var agg = l.Aggregated || rt.Aggregated;
                if (b.Op is '+' or '-') return Unify(l, rt);
                var lm = l.Type == ReportColumnType.Money; var rm = rt.Type == ReportColumnType.Money;
                if (b.Op == '*')
                {
                    if (lm && rm) throw new FormulaException("formula_type", "money*money");
                    if (lm) return l with { Aggregated = agg };
                    if (rm) return rt with { Aggregated = agg };
                    if (l.Type is null) return rt with { Aggregated = agg };
                    if (rt.Type is null) return l with { Aggregated = agg };
                    return new FormulaType(l.Type == rt.Type ? l.Type : ReportColumnType.Exact, null, agg);
                }
                // division
                if (rm && !lm) throw new FormulaException("formula_type", "x/money");
                if (lm && rm) { if (l.MoneyDomain != rt.MoneyDomain) throw new FormulaException("formula_mixed_currency"); return new FormulaType(ReportColumnType.Exact, null, agg); }
                if (lm) return l with { Aggregated = agg };
                if (l.Type is ReportColumnType.Integer or null) return new FormulaType(ReportColumnType.Exact, null, agg);
                return l with { Aggregated = agg };
            }
            case FormulaCompare c: { var u = Unify(Check(c.Left, sym, insideAggregate), Check(c.Right, sym, insideAggregate)); return u; }
            case FormulaIf f:
            {
                Check(f.Condition, sym, insideAggregate);
                return Unify(Check(f.Then, sym, insideAggregate), Check(f.Else, sym, insideAggregate));
            }
            case FormulaCall c: return CheckCall(c, sym, insideAggregate);
            default: throw new FormulaException("formula_syntax");
        }
    }

    private static FormulaType CheckCall(FormulaCall c, IReadOnlyDictionary<string, FormulaSymbol> sym, bool insideAggregate)
    {
        if (FormulaParser.IsAggregate(c))
        {
            if (c.Args.Count != 1 || c.Args[0] is not FormulaReference) throw new FormulaException("formula_arity", c.Function);
            if (insideAggregate) throw new FormulaException("formula_type", "nested aggregate");
            var a = Check(c.Args[0], sym, true);
            // an aggregate over a row-currency money column is checked per group at run time (one currency per group)
            return c.Function switch
            {
                "count" => new FormulaType(ReportColumnType.Integer, null, true),
                "avg" => new FormulaType(a.Type == ReportColumnType.Integer ? ReportColumnType.Exact : a.Type, a.MoneyDomain, true),
                _ => a with { Aggregated = true },
            };
        }
        switch (c.Function)
        {
            case "round":
            {
                if (c.Args.Count != 2 || c.Args[1] is not FormulaNumber { Value: var digits } || digits != decimal.Truncate(digits) || digits < 0 || digits > FormulaLimits.MaxRoundDigits) throw new FormulaException("formula_round_digits");
                return Check(c.Args[0], sym, insideAggregate);
            }
            case "abs":
                if (c.Args.Count != 1) throw new FormulaException("formula_arity", "abs");
                return Check(c.Args[0], sym, insideAggregate);
            case "min": case "max":
            {
                if (c.Args.Count < 2) throw new FormulaException("formula_arity", c.Function);
                var t = Check(c.Args[0], sym, insideAggregate);
                for (var i = 1; i < c.Args.Count; i++) t = Unify(t, Check(c.Args[i], sym, insideAggregate));
                return t;
            }
            default: throw new FormulaException("formula_unknown_function", c.Function);
        }
    }
}

// ------------------------------------------------------------------------------------------------------------- evaluator

/// <summary>Supplies values to the evaluator: the row's own numeric cells and the aggregates of the row's group. A null cell is an absent value.</summary>
public interface IFormulaContext
{
    decimal? Value(string name);
    /// <summary>sum/avg/count/min/max of one column over the group of the current row (nulls skipped; sum of nothing is 0, avg/min/max of nothing is null).</summary>
    decimal? Aggregate(string function, string name);
}

/// <summary>
/// Exact decimal evaluation. A null operand makes the result null (an absent value is never silently 0 in scalar arithmetic). Division by zero and decimal overflow are named refusals
/// (<c>formula_division_by_zero</c>, <c>formula_overflow</c>), never an exception to the caller. <c>round</c> rounds away from zero (the project's pricing, costing and tax rounding; NEEDS N-10).
/// </summary>
public static class FormulaEvaluator
{
    public static bool TryEvaluate(FormulaNode node, IFormulaContext ctx, out decimal? value, out FormulaError? error)
    {
        value = null; error = null;
        try { value = Eval(node, ctx); return true; }
        catch (FormulaException e) { error = e.Error; return false; }
        catch (OverflowException) { error = new FormulaError("formula_overflow"); return false; }
    }

    private static decimal? Eval(FormulaNode n, IFormulaContext ctx)
    {
        switch (n)
        {
            case FormulaNumber x: return x.Value;
            case FormulaReference r: return ctx.Value(r.Name);
            case FormulaNegate g: return -Eval(g.Operand, ctx);
            case FormulaBinary b:
            {
                var l = Eval(b.Left, ctx); var r = Eval(b.Right, ctx);
                if (l is null || r is null) { if (b.Op == '/' && r == 0m) throw new FormulaException("formula_division_by_zero"); return null; }
                return b.Op switch
                {
                    '+' => checked(l.Value + r.Value),
                    '-' => checked(l.Value - r.Value),
                    '*' => checked(l.Value * r.Value),
                    _ => r.Value == 0m ? throw new FormulaException("formula_division_by_zero") : checked(l.Value / r.Value),
                };
            }
            case FormulaIf f:
            {
                // a missing (null) operand in the condition makes the whole result null, never the else branch (contract: "a missing operand makes the result null (never 0)")
                if (Compare(f.Condition, ctx) is not { } taken) return null;
                return taken ? Eval(f.Then, ctx) : Eval(f.Else, ctx);
            }
            case FormulaCall c: return Call(c, ctx);
            default: throw new FormulaException("formula_syntax");
        }
    }

    private static bool? Compare(FormulaCompare c, IFormulaContext ctx)
    {
        var l = Eval(c.Left, ctx); var r = Eval(c.Right, ctx);
        if (l is null || r is null) return null;
        return c.Op switch { "<" => l < r, "<=" => l <= r, ">" => l > r, ">=" => l >= r, "=" => l == r, _ => l != r };
    }

    private static decimal? Call(FormulaCall c, IFormulaContext ctx)
    {
        if (FormulaParser.IsAggregate(c)) return ctx.Aggregate(c.Function, ((FormulaReference)c.Args[0]).Name);
        switch (c.Function)
        {
            case "abs": return Eval(c.Args[0], ctx) is { } a ? Math.Abs(a) : null;
            case "round":
            {
                var v = Eval(c.Args[0], ctx);
                var digits = (int)((FormulaNumber)c.Args[1]).Value;
                return v is null ? null : decimal.Round(v.Value, digits, MidpointRounding.AwayFromZero);
            }
            default:
            {
                decimal? best = null; var any = false;
                foreach (var arg in c.Args)
                {
                    var v = Eval(arg, ctx);
                    if (v is null) return null;
                    best = !any ? v : c.Function == "min" ? Math.Min(best!.Value, v.Value) : Math.Max(best!.Value, v.Value);
                    any = true;
                }
                return best;
            }
        }
    }
}
