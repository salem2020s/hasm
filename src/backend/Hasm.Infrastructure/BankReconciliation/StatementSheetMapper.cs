using System.Globalization;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>Column mapping for a tabular (XLSX/CSV, already read by <see cref="ImportFileReader"/>) statement. Columns are 0-based indexes into the header; either <see cref="AmountColumn"/> or both <see cref="DebitColumn"/> and <see cref="CreditColumn"/>.</summary>
public sealed record StatementSheetMapping(
    int DateColumn, int? AmountColumn, int? DebitColumn, int? CreditColumn, int? CurrencyColumn, string? FixedCurrency, int? ReferenceColumn, int? DescriptionColumn,
    string DateFormat = "yyyy-MM-dd", char DecimalSeparator = '.', char? ThousandsSeparator = null, bool AllowNumericCells = false, string? AccountIdentifier = null);

public static class StatementSheetMapper
{
    public static ImportedStatement Map(ParsedSheet sheet, StatementSheetMapping m, StatementImportLimits limits)
    {
        ArgumentNullException.ThrowIfNull(sheet); ArgumentNullException.ThrowIfNull(m);
        if (sheet.Rows.Count > limits.MaxLines) throw new ImportRejectedException("too_many_rows");
        var single = m.AmountColumn is not null;
        if (single == (m.DebitColumn is not null || m.CreditColumn is not null) || (!single && (m.DebitColumn is null || m.CreditColumn is null))) throw new ImportRejectedException("invalid_mapping", "amount_columns");
        if ((m.CurrencyColumn is null) == (m.FixedCurrency is null)) throw new ImportRejectedException("invalid_mapping", "currency");
        if (m.FixedCurrency is not null && !StatementImportCommon.ValidCurrency(m.FixedCurrency)) throw new ImportRejectedException("invalid_currency");
        if (m.DecimalSeparator is not ('.' or ',') || m.ThousandsSeparator == m.DecimalSeparator) throw new ImportRejectedException("invalid_mapping", "separators");
        var cols = new[] { m.DateColumn, m.AmountColumn ?? 0, m.DebitColumn ?? 0, m.CreditColumn ?? 0, m.CurrencyColumn ?? 0, m.ReferenceColumn ?? 0, m.DescriptionColumn ?? 0 };
        if (cols.Any(c => c < 0 || c >= sheet.Headers.Count)) throw new ImportRejectedException("invalid_mapping", "column_out_of_range");

        var raw = new List<(DateOnly, DateOnly?, decimal, string, string?, string?)>();
        string? currency = null;
        foreach (var row in sheet.Rows)
        {
            string? Cell(int? c) => c is { } i && i < row.Cells.Length ? StatementImportCommon.Clean(row.Cells[i]) : null;
            bool Numeric(int? c) => c is { } i && row.Kinds is { } k && i < k.Length && k[i] == CellSourceKind.Number;
            var dateText = Cell(m.DateColumn);
            if (dateText is null) throw new ImportRejectedException("invalid_date", $"row_{row.RowNo}");
            if (!DateOnly.TryParseExact(m.DateFormat == "yyyy-MM-dd" ? StatementImportCommon.DateOnlyText(dateText) : dateText, m.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new ImportRejectedException("invalid_date", $"row_{row.RowNo}");
            decimal amount;
            if (single)
            {
                amount = Amount(Cell(m.AmountColumn), Numeric(m.AmountColumn), row.RowNo) ?? throw new ImportRejectedException("invalid_amount", $"row_{row.RowNo}");
            }
            else
            {
                var d = Amount(Cell(m.DebitColumn), Numeric(m.DebitColumn), row.RowNo); var c = Amount(Cell(m.CreditColumn), Numeric(m.CreditColumn), row.RowNo);
                if ((d is null) == (c is null) && !(d == 0 && c == 0)) throw new ImportRejectedException("invalid_amount", $"row_{row.RowNo}");
                if (d < 0 || c < 0) throw new ImportRejectedException("invalid_amount", $"row_{row.RowNo}");
                amount = (c ?? 0) - (d ?? 0);
            }
            var ccy = m.FixedCurrency ?? Cell(m.CurrencyColumn)?.ToUpperInvariant();
            if (!StatementImportCommon.ValidCurrency(ccy)) throw new ImportRejectedException("invalid_currency", $"row_{row.RowNo}");
            currency ??= ccy;
            if (currency != ccy) throw new ImportRejectedException("currency_mismatch", $"row_{row.RowNo}");
            raw.Add((date, null, amount, ccy!, Cell(m.ReferenceColumn), Cell(m.DescriptionColumn)));
        }
        return new ImportedStatement(m.AccountIdentifier, null, currency ?? m.FixedCurrency ?? "", null, null, StatementImportCommon.WithKeys(m.AccountIdentifier ?? "", raw), 0);

        decimal? Amount(string? text, bool numericCell, int rowNo)
        {
            if (text is null) return null;
            if (numericCell && !m.AllowNumericCells) throw new ImportRejectedException("numeric_cell_refused", $"row_{rowNo}");
            var t = m.ThousandsSeparator is { } ts ? text.Replace(ts.ToString(), "", StringComparison.Ordinal) : text;
            return StatementImportCommon.TryParseAmount(t, m.DecimalSeparator, out var v) ? v : throw new ImportRejectedException("invalid_amount", $"row_{rowNo}");
        }
    }
}
