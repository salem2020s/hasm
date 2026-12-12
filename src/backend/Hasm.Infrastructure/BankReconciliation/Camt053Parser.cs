using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>ISO 20022 camt.053.001.xx bank-to-customer statement adapter. XXE-safe: DTDs are prohibited, no resolver, no entity expansion; depth, node count and size are bounded by a streaming pre-scan before any tree is built.</summary>
public static class Camt053Parser
{
    private const string NsPrefix = "urn:iso:std:iso:20022:tech:xsd:camt.053.001.";

    public static IReadOnlyList<ImportedStatement> Parse(byte[] data, StatementImportLimits limits)
    {
        StatementImportCommon.CheckSize(data, limits);
        XDocument doc;
        try
        {
            Scan(data, limits);
            using var ms = new MemoryStream(data, writable: false);
            using var xr = XmlReader.Create(ms, Settings(limits));
            doc = XDocument.Load(xr, LoadOptions.None);
        }
        catch (XmlException) { throw new ImportRejectedException("malformed_xml"); }
        catch (InvalidOperationException) { throw new ImportRejectedException("malformed_xml"); }

        var root = doc.Root;
        if (root is null || root.Name.LocalName != "Document" || !root.Name.NamespaceName.StartsWith(NsPrefix, StringComparison.Ordinal)) throw new ImportRejectedException("unsupported_format", "not_camt_053");
        var ns = root.Name.Namespace;
        var bk = root.Element(ns + "BkToCstmrStmt") ?? throw new ImportRejectedException("malformed_statement", "no_BkToCstmrStmt");
        var stmts = bk.Elements(ns + "Stmt").ToList();
        if (stmts.Count == 0) throw new ImportRejectedException("malformed_statement", "no_Stmt");
        var result = new List<ImportedStatement>();
        var total = 0;
        foreach (var st in stmts)
        {
            var one = ParseStmt(st, ns);
            total += one.Lines.Count;
            if (total > limits.MaxLines) throw new ImportRejectedException("too_many_rows");
            result.Add(one);
        }
        return result;
    }

    private static XmlReaderSettings Settings(StatementImportLimits l) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersFromEntities = 0,
        MaxCharactersInDocument = l.MaxBytes,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        CloseInput = false,
    };

    private static void Scan(byte[] data, StatementImportLimits l)
    {
        using var ms = new MemoryStream(data, writable: false);
        using var xr = XmlReader.Create(ms, Settings(l));
        long nodes = 0;
        while (xr.Read())
        {
            if (++nodes > l.MaxXmlNodes) throw new ImportRejectedException("too_many_rows", "xml_nodes");
            if (xr.Depth > l.MaxXmlDepth) throw new ImportRejectedException("malformed_xml", "too_deep");
            // Defence in depth and documentation: with DtdProcessing.Prohibit the reader throws XmlException (mapped to malformed_xml) before a DocumentType node is ever returned, so this branch is normally unreachable; it stays as a second barrier should the reader setting ever change.
            if (xr.NodeType == XmlNodeType.DocumentType || xr.NodeType == XmlNodeType.EntityReference) throw new ImportRejectedException("malformed_xml", "dtd_prohibited");
            if (xr.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && xr.Value.Length > l.MaxLineChars) throw new ImportRejectedException("line_too_long");
            if (xr.NodeType == XmlNodeType.Element && xr.HasAttributes)
            {
                for (var ok = xr.MoveToFirstAttribute(); ok; ok = xr.MoveToNextAttribute())
                    if (xr.Value.Length > l.MaxLineChars) throw new ImportRejectedException("line_too_long");
                xr.MoveToElement();
            }
        }
    }

    private static string? Txt(XElement? e) => StatementImportCommon.Clean(e?.Value is { } v ? v.Normalize(System.Text.NormalizationForm.FormC) : null);

    private static DateOnly? DateOf(XElement? holder, XNamespace ns)
    {
        if (holder is null) return null;
        var v = Txt(holder.Element(ns + "Dt")) ?? Txt(holder.Element(ns + "DtTm"));
        if (v is null) return null;
        v = StatementImportCommon.DateOnlyText(v);
        return DateOnly.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : throw new ImportRejectedException("invalid_date");
    }

    private static (decimal Signed, string Ccy) Money(XElement parent, XNamespace ns, bool applyReversal)
    {
        var amt = parent.Element(ns + "Amt") ?? throw new ImportRejectedException("malformed_statement", "no_Amt");
        var ccy = amt.Attribute("Ccy")?.Value;
        if (!StatementImportCommon.ValidCurrency(ccy)) throw new ImportRejectedException("invalid_currency");
        if (!StatementImportCommon.TryParseAmount(amt.Value, '.', out var v) || v < 0 || amt.Value.Trim().StartsWith('+')) throw new ImportRejectedException("invalid_amount");
        var cd = Txt(parent.Element(ns + "CdtDbtInd")) ?? throw new ImportRejectedException("malformed_statement", "no_CdtDbtInd");
        var sign = cd switch { "CRDT" => 1, "DBIT" => -1, _ => throw new ImportRejectedException("malformed_statement", "bad_CdtDbtInd") };
        if (applyReversal)
        {
            var rv = Txt(parent.Element(ns + "RvslInd"));
            if (rv is "true" or "1") sign = -sign;
            else if (rv is not (null or "false" or "0")) throw new ImportRejectedException("malformed_statement", "bad_RvslInd");
        }
        return (sign * v, ccy!);
    }

    private static ImportedStatement ParseStmt(XElement st, XNamespace ns)
    {
        var acct = st.Element(ns + "Acct")?.Element(ns + "Id");
        var accountId = Txt(acct?.Element(ns + "IBAN")) ?? Txt(acct?.Element(ns + "Othr")?.Element(ns + "Id"));
        var number = Txt(st.Element(ns + "ElctrncSeqNb")) ?? Txt(st.Element(ns + "Id"));
        decimal? opening = null, closing = null; string? currency = st.Element(ns + "Acct")?.Element(ns + "Ccy")?.Value;
        foreach (var b in st.Elements(ns + "Bal"))
        {
            var code = Txt(b.Element(ns + "Tp")?.Element(ns + "CdOrPrtry")?.Element(ns + "Cd"));
            if (code is not ("OPBD" or "CLBD")) continue;
            var (v, c) = Money(b, ns, false);
            if (currency is not null && currency != c) throw new ImportRejectedException("malformed_statement", "currency_mismatch");
            currency = c;
            if (code == "OPBD") { if (opening is not null) throw new ImportRejectedException("malformed_statement", "duplicate_OPBD"); opening = v; }
            else { if (closing is not null) throw new ImportRejectedException("malformed_statement", "duplicate_CLBD"); closing = v; }
        }
        var raw = new List<(DateOnly, DateOnly?, decimal, string, string?, string?)>();
        var skipped = 0;
        foreach (var n in st.Elements(ns + "Ntry"))
        {
            var status = Txt(n.Element(ns + "Sts")) ?? Txt(n.Element(ns + "Sts")?.Element(ns + "Cd"));
            if (status is not null and not "BOOK") { skipped++; continue; }
            var (v, c) = Money(n, ns, true);
            currency ??= c;
            if (c != currency) throw new ImportRejectedException("malformed_statement", "currency_mismatch");
            var book = DateOf(n.Element(ns + "BookgDt"), ns) ?? throw new ImportRejectedException("malformed_statement", "no_BookgDt");
            var val = DateOf(n.Element(ns + "ValDt"), ns);
            var tx = n.Element(ns + "NtryDtls")?.Element(ns + "TxDtls");
            var reference = Txt(tx?.Element(ns + "Refs")?.Element(ns + "EndToEndId")) is { } e && e != "NOTPROVIDED" ? e : Txt(n.Element(ns + "NtryRef")) ?? Txt(n.Element(ns + "AcctSvcrRef"));
            var desc = Txt(tx?.Element(ns + "RmtInf")?.Element(ns + "Ustrd")) ?? Txt(n.Element(ns + "AddtlNtryInf"));
            raw.Add((book, val, v, c, reference, desc));
        }
        if (currency is null) throw new ImportRejectedException("malformed_statement", "no_currency");
        StatementImportCommon.VerifyBalances(opening, closing, raw.Select(r => r.Item3));
        return new ImportedStatement(accountId, number, currency, opening, closing, StatementImportCommon.WithKeys(accountId ?? "", raw), skipped);
    }
}
