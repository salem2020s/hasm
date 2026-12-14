using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Hasm.Infrastructure.PrintTemplates.Layout;

/// <summary>
/// Phase 3.26 P1: lays the VALIDATED node tree of a template out on A4, A5 or thermal pages. PURE with respect to I/O (no network, no file, no clock): same template body + same data + same options = the same drawing operations.
/// The node vocabulary is the existing closed one (<see cref="PrintTemplateVocabulary"/>); this layer only decides geometry. Values are strings already formatted by the caller. Limits: pages, lines, table width and rows; anything beyond is refused with a named code.
/// Table rows are never split across pages (no orphan row); a table's header rows repeat on every page; paragraphs break by lines keeping at least two lines on each side when they have four or more.
/// </summary>
public static class PrintLayoutEngine
{
    public const int MaxTotalLines = 60_000;
    public const int MaxValueChars = 20_000;
    public const int MaxTableColumns = 24;
    public const int MaxTableRows = 20_000;
    private const float LineFactor = 1.35f, Pad = 3f, MinColumn = 24f;

    private sealed class LayoutStop(string code) : Exception(code) { public string Code { get; } = code; }

    private readonly record struct Seg(string Text, bool Bold, bool Numeric);
    private sealed record Line(List<Seg> Segs, float Width);
    private sealed record Ctx(bool Rtl, string? Align, bool Bold, float SizeFactor, float Indent, bool Numeric, bool InInline, string? ListName, IReadOnlyDictionary<string, string?>? Item, string? ListKind, int[]? Counter);

    private abstract record Block;
    private sealed record ParaBlock(List<Line> Lines, float Size, bool Rtl, string? Align, float Indent, float After) : Block;
    private sealed record RuleBlock : Block;
    private sealed record BarBlock(Barcode.BarcodeSymbol Symbol, bool Rtl, string? Align) : Block;
    private const float BarHeight = 34f, BarMinModule = 0.6f, BarMaxModule = 1.4f;
    private sealed record RowUnit(float Height, Action<List<PrintOp>, float> Emit);
    private sealed record TableBlock(List<RowUnit> Header, List<RowUnit> Body) : Block;

    public static PrintLayoutResult Layout(string body, PrintDataDictionary dictionary, PrintRenderData data, PrintLayoutOptions options, PrintTemplateLimits? limits = null)
    {
        limits ??= new PrintTemplateLimits();
        if (dictionary is null || data is null || options is null || !options.IsValid) return PrintLayoutResult.Fail("layout_input_invalid");
        var issues = PrintTemplateValidator.Validate(body, dictionary, limits);
        if (issues.Count > 0) return PrintLayoutResult.Fail("template_invalid:" + issues[0].Code);
        var geo = PrintPageGeometry.For(options.Paper, options.ThermalWidthMm);
        using var metrics = new PrintTextMetrics();
        using var doc = JsonDocument.Parse(body);
        try
        {
            var b = new Builder(dictionary, data, limits, geo, metrics);
            var root = new Ctx(options.Rtl, null, false, 1f, 0f, false, false, null, null, null, null);
            b.Walk(doc.RootElement.GetProperty("nodes"), root);
            b.Flush(root.Rtl, root.Align, root.Indent);
            return Paginate(b.Blocks, geo, options, metrics);
        }
        catch (LayoutStop s) { return PrintLayoutResult.Fail(s.Code); }
    }

    // ---------------------------------------------------------------- building

    private sealed class Builder(PrintDataDictionary dict, PrintRenderData data, PrintTemplateLimits lim, PrintPageGeometry geo, PrintTextMetrics m)
    {
        public readonly List<Block> Blocks = [];
        private readonly List<Seg> inline = [];
        private Ctx? bufCtx;
        private int items, lines;
        private int cellMode;
        public float ContentWidth => geo.Width - 2 * geo.MarginX;

        public void Count(int n) { lines += n; if (lines > MaxTotalLines) throw new LayoutStop("print_too_many_lines"); }

        // text expansion: same rules as the existing renderer (control characters and U+202A..U+202E stripped, a missing value is an error)
        private static void AppendClean(StringBuilder sb, string s, bool literal)
        {
            foreach (var ch in s)
            {
                if (char.IsControl(ch)) { if (ch == '\n' && !literal) sb.Append('\n'); else if (ch is '\n' or '\t') sb.Append(' '); continue; }
                if ((int)ch is >= 0x202A and <= 0x202E) continue;
                sb.Append(ch);
            }
        }

        private string Expand(string text, Ctx c)
        {
            var sb = new StringBuilder();
            var pos = 0;
            foreach (System.Text.RegularExpressions.Match mt in PrintTemplateVocabulary.Placeholder.Matches(text))
            {
                AppendClean(sb, text[pos..mt.Index], true);
                var path = mt.Groups[1].Value.Trim();
                string? value;
                if (path.StartsWith("item.", StringComparison.Ordinal)) { if (c.Item is null || !c.Item.TryGetValue(path[5..], out value)) throw new LayoutStop("placeholder_value_missing"); }
                else if (!data.Scalars.TryGetValue(path, out value)) throw new LayoutStop("placeholder_value_missing");
                if (value is { Length: > MaxValueChars }) throw new LayoutStop("print_value_too_long");   // a hostile value must not turn wrapping into unbounded work
                AppendClean(sb, value ?? string.Empty, false);
                pos = mt.Index + mt.Length;
            }
            AppendClean(sb, text[pos..], true);
            return sb.ToString();
        }

        private void AddInline(string text, Ctx c)
        {
            if (text.Length == 0) return;
            if (inline.Count == 0) bufCtx = c;
            inline.Add(new Seg(text, c.Bold, c.Numeric));
        }

        /// <summary>Turns the pending inline content into a paragraph (inside a table cell the pending content is only terminated, the cell collects it).</summary>
        public void Flush(bool rtl, string? align, float indent, float after = 4f)
        {
            if (cellMode > 0) { if (inline.Count > 0 && inline[^1].Text != "\n") inline.Add(new Seg("\n", false, false)); return; }
            if (inline.Count == 0) return;
            var c = bufCtx!;
            var segs = Trim(inline.ToList());
            inline.Clear();
            if (segs.Count == 0) return;
            var size = geo.BodySize * c.SizeFactor;
            var ls = Wrap(segs, ContentWidth - c.Indent, size, c.Rtl);
            Count(ls.Count);
            Blocks.Add(new ParaBlock(ls, size, c.Rtl, c.Align, c.Indent, after));
        }

        private static List<Seg> Trim(List<Seg> segs)
        {
            while (segs.Count > 0 && string.IsNullOrWhiteSpace(segs[^1].Text.Replace("\n", " "))) segs.RemoveAt(segs.Count - 1);
            while (segs.Count > 0 && string.IsNullOrWhiteSpace(segs[0].Text.Replace("\n", " "))) segs.RemoveAt(0);
            return segs;
        }

        public List<Line> Wrap(List<Seg> segs, float max, float size, bool rtl)
        {
            max = Math.Max(max, 10f);
            var result = new List<Line>();
            var cur = new List<Seg>(); float curW = 0;
            void Push() { result.Add(new Line(cur, curW)); cur = []; curW = 0; if (result.Count > MaxTotalLines) throw new LayoutStop("print_too_many_lines"); }
            foreach (var seg in segs)
            {
                var parts = seg.Text.Split('\n');
                for (var pi = 0; pi < parts.Length; pi++)
                {
                    if (pi > 0) Push();
                    foreach (var word in parts[pi].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var ww = m.Measure(word, seg.Bold, size, rtl, seg.Numeric);
                        var sp = cur.Count == 0 ? 0f : m.Measure(" ", seg.Bold, size, rtl);
                        if (curW + sp + ww <= max) { Add(ref cur, seg, word, cur.Count > 0); curW += sp + ww; continue; }
                        if (cur.Count > 0) Push();
                        if (ww > max)
                        {
                            var pieces = m.Wrap(word, max, seg.Bold, size, rtl, seg.Numeric, 2000);
                            if (pieces.Count > 2000) throw new LayoutStop("print_too_many_lines");
                            for (var k = 0; k < pieces.Count - 1; k++) { Add(ref cur, seg, pieces[k], false); curW = m.Measure(pieces[k], seg.Bold, size, rtl, seg.Numeric); Push(); }
                            Add(ref cur, seg, pieces[^1], false); curW = m.Measure(pieces[^1], seg.Bold, size, rtl, seg.Numeric);
                        }
                        else { Add(ref cur, seg, word, false); curW = ww; }
                    }
                }
            }
            if (cur.Count > 0 || result.Count == 0) Push();
            return result;
        }

        private static void Add(ref List<Seg> line, Seg style, string word, bool space)
        {
            if (line.Count > 0 && line[^1].Bold == style.Bold && line[^1].Numeric == style.Numeric) { var l = line[^1]; line[^1] = l with { Text = l.Text + (space ? " " : "") + word }; }
            else
            {
                if (space && line.Count > 0) line[^1] = line[^1] with { Text = line[^1].Text + " " };
                line.Add(new Seg(word, style.Bold, style.Numeric));
            }
        }

        private static Ctx Attrs(JsonElement el, Ctx c)
        {
            if (!el.TryGetProperty("attrs", out var a)) return c;
            var r = c;
            if (a.TryGetProperty("dir", out var d)) r = r with { Rtl = d.GetString() == "rtl" };
            if (a.TryGetProperty("align", out var al)) r = r with { Align = al.GetString() };
            if (a.TryGetProperty("class", out var cl) && cl.GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("num")) r = r with { Numeric = true };
            return r;
        }

        public void Walk(JsonElement nodes, Ctx c)
        {
            foreach (var n in nodes.EnumerateArray())
            {
                switch (n.GetProperty("t").GetString())
                {
                    case "text":
                        {
                            var raw = n.GetProperty("text").GetString()!;
                            var kind = BarcodeKind(raw);
                            if (kind is not null)
                            {
                                var value = Expand(raw.Trim(), c);
                                var enc = kind == "ean13" ? Barcode.Ean13.Encode(value) : Barcode.Code128.Encode(value);
                                if (!enc.IsOk) throw new LayoutStop(enc.Error!);
                                if (cellMode > 0) AddInline(value, c);
                                else { Flush(c.Rtl, c.Align, c.Indent); Blocks.Add(new BarBlock(enc.Symbol!, c.Rtl, c.Align)); }
                                break;
                            }
                            AddInline(CollapseLiteral(Expand(raw, c)), c);
                            break;
                        }
                    case "each":
                        {
                            var over = n.GetProperty("over").GetString()!;
                            if (!data.Lists.TryGetValue(over, out var rows)) throw new LayoutStop("list_value_missing");
                            foreach (var row in rows)
                            {
                                if (++items > lim.MaxRepeatItems) throw new LayoutStop("too_many_repeat_items");
                                Walk(n.GetProperty("nodes"), c with { ListName = over, Item = row });
                            }
                            break;
                        }
                    case "el": Element(n, c); break;
                }
            }
        }

        private static readonly System.Text.RegularExpressions.Regex BarcodePlaceholder = new(@"^\s*\{\{\s*barcode_(code128|ean13)\.[a-z0-9_.]+\s*\}\}\s*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        /// <summary>N-326-8: a barcode is a text node that is exactly one placeholder whose dictionary path starts with <c>barcode_code128.</c> or <c>barcode_ean13.</c>; the value is the data to encode. The node vocabulary is not extended.</summary>
        private static string? BarcodeKind(string raw)
        {
            if (raw.Length > 120 || !raw.Contains("{{barcode_", StringComparison.Ordinal) && !raw.Contains("{{ barcode_", StringComparison.Ordinal)) return null;
            try { var mt = BarcodePlaceholder.Match(raw); return mt.Success ? mt.Groups[1].Value : null; } catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { return null; }
        }

        // template literal whitespace is collapsed to single spaces; line breaks only come from br or from a value
        private static string CollapseLiteral(string s) => s;

        private void Element(JsonElement n, Ctx c)
        {
            var tag = n.GetProperty("tag").GetString()!;
            var ca = Attrs(n, c);
            n.TryGetProperty("nodes", out var kids);
            bool HasKids() => kids.ValueKind == JsonValueKind.Array;
            switch (tag)
            {
                case "span": case "em": if (HasKids()) Walk(kids, ca with { InInline = true }); break;
                case "strong": if (HasKids()) Walk(kids, ca with { Bold = true, InInline = true }); break;
                case "br": AddInline("\n", c); break;
                case "hr": Flush(c.Rtl, c.Align, c.Indent); if (cellMode == 0) Blocks.Add(new RuleBlock()); break;
                case "div": case "p":
                    Flush(c.Rtl, c.Align, c.Indent);
                    if (HasKids()) Walk(kids, ca with { InInline = false });
                    Flush(ca.Rtl, ca.Align, ca.Indent, tag == "p" ? 6f : 2f);
                    break;
                case "h1": case "h2": case "h3":
                    Flush(c.Rtl, c.Align, c.Indent);
                    if (HasKids()) Walk(kids, ca with { Bold = true, SizeFactor = tag == "h1" ? 1.6f : tag == "h2" ? 1.35f : 1.15f, InInline = false });
                    Flush(ca.Rtl, ca.Align, ca.Indent, 6f);
                    break;
                case "ul": case "ol":
                    Flush(c.Rtl, c.Align, c.Indent);
                    if (HasKids()) Walk(kids, ca with { ListKind = tag, Counter = new int[1], Indent = c.Indent + 14f });
                    Flush(ca.Rtl, ca.Align, ca.Indent, 4f);
                    break;
                case "li":
                    Flush(c.Rtl, c.Align, c.Indent);
                    {
                        var mark = c.ListKind == "ol" && c.Counter is not null ? (++c.Counter[0]).ToString(CultureInfo.InvariantCulture) + ". " : "• ";
                        if (c.Counter is not null && c.ListKind != "ol") c.Counter[0]++;
                        AddInline(mark, ca with { Bold = false, Numeric = false });
                        if (HasKids()) Walk(kids, ca with { InInline = false });
                        Flush(ca.Rtl, ca.Align, ca.Indent, 2f);
                    }
                    break;
                case "table": Flush(c.Rtl, c.Align, c.Indent); if (cellMode == 0) Table(n, ca); break;
                default:   // thead, tbody, tr, th, td outside a table: contents are laid out as plain flow
                    if (HasKids()) Walk(kids, ca);
                    break;
            }
        }

        // ---------------------------------------------------------------- tables

        private sealed record Cell(List<Seg> Segs, int Span, bool Header, string? Align, bool Numeric, bool Rtl);
        private sealed record Row(List<Cell> Cells, bool Header);

        private void Table(JsonElement table, Ctx c)
        {
            var rows = new List<Row>();
            CollectRows(table.GetProperty("nodes"), c, false, rows);
            if (rows.Count == 0) return;
            // leading all-header rows form the repeating header
            var headerCount = 0;
            foreach (var r in rows) { if (r.Header) headerCount++; else break; }
            var cols = rows.Max(r => r.Cells.Sum(x => x.Span));
            if (cols > MaxTableColumns) throw new LayoutStop("print_table_too_wide");
            if (cols == 0) return;
            var size = geo.BodySize; var avail = ContentWidth - c.Indent;
            var nat = new float[cols];
            foreach (var r in rows)
            {
                var col = 0;
                foreach (var cell in r.Cells)
                {
                    float w = 0;
                    foreach (var p in SplitLines(cell.Segs)) w = Math.Max(w, p.Sum(s => m.Measure(s.Text, s.Bold || cell.Header, size, cell.Rtl, s.Numeric)));
                    w += 2 * Pad;
                    for (var k = 0; k < cell.Span; k++) nat[col + k] = Math.Max(nat[col + k], w / cell.Span);
                    col += cell.Span;
                }
            }
            for (var i = 0; i < cols; i++) nat[i] = Math.Max(nat[i], MinColumn);
            var total = nat.Sum();
            var widths = new float[cols];
            if (total <= avail) { var extra = (avail - total) / cols; for (var i = 0; i < cols; i++) widths[i] = nat[i] + extra; }
            else { for (var i = 0; i < cols; i++) widths[i] = nat[i] * avail / total; }
            var maxRowH = geo.Height - geo.MarginTop - geo.MarginBottom;
            var header = new List<RowUnit>(); var body = new List<RowUnit>();
            var tableLeft = geo.MarginX + (c.Rtl ? 0 : c.Indent);
            for (var ri = 0; ri < rows.Count; ri++)
            {
                var unit = BuildRow(rows[ri], widths, size, tableLeft, avail, c.Rtl, maxRowH);
                if (ri < headerCount) header.Add(unit); else body.Add(unit);
            }
            Blocks.Add(new TableBlock(header, body));
        }

        private static List<List<Seg>> SplitLines(List<Seg> segs)
        {
            var result = new List<List<Seg>> { new() };
            foreach (var s in segs)
            {
                var parts = s.Text.Split('\n');
                for (var i = 0; i < parts.Length; i++)
                {
                    if (i > 0) result.Add([]);
                    if (parts[i].Length > 0) result[^1].Add(s with { Text = parts[i] });
                }
            }
            return result;
        }

        private RowUnit BuildRow(Row row, float[] widths, float size, float tableLeft, float tableWidth, bool rtl, float maxRowH)
        {
            var laid = new List<(Cell Cell, int Col, float W, List<Line> Lines)>();
            var col = 0; var maxLines = 1;
            foreach (var cell in row.Cells)
            {
                float w = 0; for (var k = 0; k < cell.Span && col + k < widths.Length; k++) w += widths[col + k];
                var segs = Trim(cell.Segs.Select(s => s with { Bold = s.Bold || cell.Header }).ToList());
                var ls = Wrap(segs, w - 2 * Pad, size, cell.Rtl);
                Count(ls.Count);
                maxLines = Math.Max(maxLines, ls.Count);
                laid.Add((cell, col, w, ls));
                col += cell.Span;
            }
            var lineH = size * LineFactor;
            var height = maxLines * lineH + 2 * Pad;
            if (height > maxRowH) throw new LayoutStop("print_row_too_tall");
            var fill = row.Header;
            return new RowUnit(height, (ops, y) =>
            {
                foreach (var (cell, c0, w, ls) in laid)
                {
                    float before = 0; for (var k = 0; k < c0; k++) before += widths[k];
                    var x = rtl ? tableLeft + tableWidth - before - w : tableLeft + before;
                    ops.Add(new PrintRectOp(x, y, w, height, fill));
                    ops.Add(new PrintRectOp(x, y, w, height, false));
                    var align = cell.Align ?? (cell.Numeric ? (rtl ? "left" : "right") : null);
                    for (var li = 0; li < ls.Count; li++)
                        EmitLine(ops, ls[li], x + Pad, w - 2 * Pad, y + Pad + li * lineH + size, size, align, cell.Rtl);
                }
            });
        }

        private void CollectRows(JsonElement nodes, Ctx c, bool inHead, List<Row> rows)
        {
            foreach (var n in nodes.EnumerateArray())
            {
                var t = n.GetProperty("t").GetString();
                if (t == "each")
                {
                    var over = n.GetProperty("over").GetString()!;
                    if (!data.Lists.TryGetValue(over, out var list)) throw new LayoutStop("list_value_missing");
                    foreach (var item in list)
                    {
                        if (++items > lim.MaxRepeatItems) throw new LayoutStop("too_many_repeat_items");
                        CollectRows(n.GetProperty("nodes"), c with { ListName = over, Item = item }, inHead, rows);
                    }
                }
                else if (t == "el")
                {
                    var tag = n.GetProperty("tag").GetString();
                    var ca = Attrs(n, c);
                    if (!n.TryGetProperty("nodes", out var kids)) continue;
                    if (tag is "thead") CollectRows(kids, ca, true, rows);
                    else if (tag is "tbody") CollectRows(kids, ca, false, rows);
                    else if (tag == "tr")
                    {
                        var cells = new List<Cell>();
                        CollectCells(kids, ca, cells);
                        if (cells.Count > 0)
                        {
                            if (rows.Count + 1 > MaxTableRows) throw new LayoutStop("print_table_too_long");
                            rows.Add(new Row(cells, inHead || cells.All(x => x.Header)));
                        }
                    }
                }
            }
        }

        private void CollectCells(JsonElement nodes, Ctx c, List<Cell> cells)
        {
            foreach (var n in nodes.EnumerateArray())
            {
                var t = n.GetProperty("t").GetString();
                if (t == "each")
                {
                    var over = n.GetProperty("over").GetString()!;
                    if (!data.Lists.TryGetValue(over, out var list)) throw new LayoutStop("list_value_missing");
                    foreach (var item in list)
                    {
                        if (++items > lim.MaxRepeatItems) throw new LayoutStop("too_many_repeat_items");
                        CollectCells(n.GetProperty("nodes"), c with { ListName = over, Item = item }, cells);
                    }
                }
                else if (t == "el" && n.GetProperty("tag").GetString() is "td" or "th")
                {
                    var tag = n.GetProperty("tag").GetString();
                    var ca = Attrs(n, c);
                    var span = 1;
                    if (n.TryGetProperty("attrs", out var a) && a.TryGetProperty("colspan", out var cs)) span = Math.Min(int.Parse(cs.GetString()!, CultureInfo.InvariantCulture), MaxTableColumns);
                    var saved = inline.ToList(); var savedCtx = bufCtx;
                    inline.Clear(); cellMode++;
                    try
                    {
                        if (n.TryGetProperty("nodes", out var kids)) Walk(kids, ca with { Bold = ca.Bold || tag == "th", InInline = true });
                        var segs = inline.ToList();
                        cells.Add(new Cell(segs, span, tag == "th", ca.Align, ca.Numeric, ca.Rtl));
                    }
                    finally { cellMode--; inline.Clear(); inline.AddRange(saved); bufCtx = savedCtx; }
                }
            }
        }

        public void EmitLine(List<PrintOp> ops, Line line, float x0, float width, float baseline, float size, string? align, bool rtl)
        {
            var a = align ?? (rtl ? "right" : "left");
            var x = a switch { "right" => x0 + width - line.Width, "center" => x0 + (width - line.Width) / 2, _ => x0 };
            if (x < x0) x = x0;
            if (rtl)
            {
                var cursor = x + line.Width;
                foreach (var s in line.Segs)
                {
                    var w = m.Measure(s.Text, s.Bold, size, true, s.Numeric);
                    cursor -= w;
                    ops.Add(new PrintTextOp(cursor, baseline, s.Text, s.Bold, size, s.Numeric, true));
                }
            }
            else
            {
                var cursor = x;
                foreach (var s in line.Segs)
                {
                    ops.Add(new PrintTextOp(cursor, baseline, s.Text, s.Bold, size, s.Numeric, false));
                    cursor += m.Measure(s.Text, s.Bold, size, false, s.Numeric);
                }
            }
        }
    }

    // ---------------------------------------------------------------- pagination

    private static PrintLayoutResult Paginate(List<Block> blocks, PrintPageGeometry geo, PrintLayoutOptions o, PrintTextMetrics m)
    {
        var pages = new List<List<PrintOp>>();
        var ends = new List<float>();
        var ops = new List<PrintOp>();
        var top = geo.MarginTop; var bottom = geo.Height - geo.MarginBottom;
        var y = top;
        var helper = new Builder(PrintDataDictionary.Empty, new PrintRenderData(new Dictionary<string, string?>(), new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>()), new PrintTemplateLimits(), geo, m);

        void NewPage()
        {
            pages.Add(ops); ends.Add(y); ops = []; y = top;
            if (pages.Count >= o.MaxPages) throw new LayoutStop("print_too_many_pages");
        }
        try
        {
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case RuleBlock:
                        if (y + 8 > bottom && y > top) NewPage();
                        ops.Add(new PrintLineOp(geo.MarginX, y + 3, geo.Width - geo.MarginX, y + 3, 0.5f)); y += 8;
                        break;
                    case BarBlock bb:
                        {
                            var avail = geo.Width - 2 * geo.MarginX;
                            var mw = Math.Min(BarMaxModule, avail / bb.Symbol.TotalModules);
                            if (mw < BarMinModule) throw new LayoutStop("barcode_too_wide");
                            var textSize = geo.BodySize - 1f;
                            var h = BarHeight + textSize * LineFactor + 6f;
                            if (y + h > bottom && y > top) NewPage();
                            var w = bb.Symbol.TotalModules * mw;
                            var align = bb.Align ?? (bb.Rtl ? "right" : "left");
                            var sx = align switch { "right" => geo.Width - geo.MarginX - w, "center" => geo.MarginX + (avail - w) / 2, _ => geo.MarginX };
                            var bx = sx + bb.Symbol.QuietBefore * mw;
                            for (var wi = 0; wi < bb.Symbol.Widths.Count; wi++)
                            {
                                var bw = bb.Symbol.Widths[wi] * mw;
                                if (wi % 2 == 0) ops.Add(new PrintBarOp(bx, y, bw, BarHeight));
                                bx += bw;
                            }
                            var tw = m.Measure(bb.Symbol.HumanText, false, textSize, false, true);
                            ops.Add(new PrintTextOp(sx + (w - tw) / 2, y + BarHeight + textSize + 2f, bb.Symbol.HumanText, false, textSize, true, false));
                            y += h;
                            break;
                        }
                    case ParaBlock p:
                        {
                            var lineH = p.Size * LineFactor;
                            var width = geo.Width - 2 * geo.MarginX - p.Indent;
                            var x0 = geo.MarginX + (p.Rtl ? 0 : p.Indent);
                            var i = 0; var n = p.Lines.Count;
                            while (i < n)
                            {
                                var fit = (int)Math.Floor((bottom - y) / lineH);
                                var remaining = n - i;
                                int take;
                                if (fit >= remaining) take = remaining;
                                else
                                {
                                    take = fit;
                                    if (remaining >= 4) { if (remaining - take < 2) take = remaining - 2; if (take < 2) take = 0; }
                                    else take = 0;
                                    if (take == 0 && y <= top) take = Math.Max(1, fit);   // at the top of a page the paragraph must progress
                                }
                                if (take == 0) { NewPage(); continue; }
                                for (var k = 0; k < take; k++) helper.EmitLine(ops, p.Lines[i + k], x0, width, y + k * lineH + (lineH - p.Size) / 2 + p.Size * 0.85f, p.Size, p.Align, p.Rtl);
                                y += take * lineH; i += take;
                                if (i < n) NewPage();
                            }
                            y += p.After;
                            break;
                        }
                    case TableBlock t:
                        {
                            var headH = t.Header.Sum(r => r.Height);
                            void EmitHeader() { foreach (var h in t.Header) { h.Emit(ops, y); y += h.Height; } }
                            if (t.Body.Count == 0)
                            {
                                if (y + headH > bottom && y > top) NewPage();
                                EmitHeader(); y += 6; break;
                            }
                            var first = true;
                            foreach (var row in t.Body)
                            {
                                if (headH + row.Height > bottom - top) throw new LayoutStop("print_row_too_tall");
                                if (first)
                                {
                                    if (y + headH + row.Height > bottom && y > top) NewPage();   // the header never stays alone at the bottom of a page
                                    EmitHeader(); first = false;
                                }
                                else if (y + row.Height > bottom) { NewPage(); EmitHeader(); }
                                row.Emit(ops, y); y += row.Height;
                            }
                            y += 6;
                            break;
                        }
                }
            }
            pages.Add(ops); ends.Add(y);
        }
        catch (LayoutStop s) { return PrintLayoutResult.Fail(s.Code); }

        // footer pass (page x of y); the roll of a thermal printer has none when it is one piece
        var total = pages.Count;
        var result = new List<PrintPage>(total);
        for (var i = 0; i < total; i++)
        {
            var pops = pages[i];
            var height = geo.Continuous ? Math.Min(PrintPageGeometry.MaxContinuousHeight, ends[i] + geo.MarginBottom) : geo.Height;
            if (!geo.Continuous || total > 1)
            {
                var label = o.Rtl ? $"صفحة {i + 1} من {total}" : $"Page {i + 1} of {total}";
                var size = geo.BodySize - 1.5f;
                var w = m.Measure(label, false, size, o.Rtl);
                pops.Add(new PrintTextOp((geo.Width - w) / 2, height - geo.MarginBottom / 2 + size / 3, label, false, size, false, o.Rtl));
            }
            result.Add(new PrintPage(geo.Width, height, pops));
        }
        return new PrintLayoutResult(true, result, null, geo.MarginX);
    }
}
