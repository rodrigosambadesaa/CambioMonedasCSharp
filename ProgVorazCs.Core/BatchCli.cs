using System.Globalization;
using System.Numerics;
using System.Text;

namespace ProgVorazCs.Core;

/// <summary>Batch CSV processing, corresponding to batch_cli.c in the C reference.</summary>
public sealed partial class PortableServices
{
    // TextReader.ReadLine accepts bare CR as a line separator, unlike the
    // native implementations. Only LF ends a record; strip exactly one CR
    // at its end, then let ParseBatchFields reject interior controls.
    // Preserve the last unterminated record and arbitrary-precision amounts.
    private static string? ReadBatchRecord(TextReader input)
    {
        var record = new StringBuilder();
        int character;
        while ((character = input.Read()) != -1 && character != '\n')
        {
            record.Append((char)character);
        }

        if (character == -1 && record.Length == 0)
            return null;

        if (record.Length > 0 && record[record.Length - 1] == '\r')
            --record.Length;

        return record.ToString();
    }

    // Match the native input contract: unquoted, at most four fields.
    // Preserve trailing empty fields and reject controls rather than silently
    // normalizing invalid monetary quantities.
    private static string[]? ParseBatchFields(string line)
    {
        if (line.Any(c => c < 32 && c != '\t'))
            return null;
        string[] fields = line.Split(',');
        if (fields.Length > 4)
            return null;
        for (int i = 0; i < fields.Length; i++)
            fields[i] = fields[i].Trim(' ', '\t');
        return fields;
    }

    private static bool TryBatchCount(string text, out int result)
    {
        result = 0;
        if (text.Length == 0)
            return false;
        foreach (char character in text)
        {
            if (character < '0' || character > '9')
                return false;
            int digit = character - '0';
            if (result > (int.MaxValue - digit) / 10)
                return false;
            result = result * 10 + digit;
        }
        return true;
    }

    private static bool TryBatchRange(string text, out int minimum, out int? maximum)
    {
        minimum = 0;
        maximum = null;
        if (text.Length == 0)
            return true;

        bool exact = text[0] == '=';
        if (exact)
        {
            if (!TryBatchCount(text[1..], out minimum))
                return false;
            maximum = minimum;
            return true;
        }

        int dash = text.IndexOf('-');
        if (dash < 0)
        {
            if (!TryBatchCount(text, out int upper))
                return false;
            maximum = upper;
            return true;
        }

        if (!TryBatchCount(text[..dash], out minimum) ||
            !TryBatchCount(text[(dash + 1)..], out int limit) || minimum > limit)
            return false;
        maximum = limit;
        return true;
    }

    private static void RejectBatchRow(TextWriter output, TextWriter? log,
        long line, string amount, string note, string diagnostic)
    {
        CsvIo.WriteRow(output, "", "", amount, "ERROR", note);
        DiagnosticLogger.Write(log, diagnostic + " at line " + line.ToString(CultureInfo.InvariantCulture));
    }

    public void RunBatch(TextReader input, TextWriter output, bool english = false, TextWriter? log = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        CsvIo.WriteHeader(output, english);
        long lineNumber = 0;
        string? line;
        while ((line = ReadBatchRecord(input)) != null)
        {
            ++lineNumber;
            string[]? fields = ParseBatchFields(line);
            if (fields is null)
            {
                RejectBatchRow(output, log, lineNumber, "", english ? "invalid row" : "fila invalida",
                    "invalid CSV row");
                continue;
            }

            if (fields.Length == 1 && fields[0].Length == 0)
                continue;
            if (lineNumber == 1 && (fields[0].Equals("mode", StringComparison.OrdinalIgnoreCase) ||
                fields[0].Equals("modo", StringComparison.OrdinalIgnoreCase)))
                continue;

            string mode = fields[0].ToLowerInvariant();
            if (mode.Length == 0)
                mode = "a";
            string amountText = fields.ElementAtOrDefault(2) ?? "0";
            if (mode is not ("a" or "b" or "c"))
            {
                RejectBatchRow(output, log, lineNumber, amountText, english ? "invalid mode" : "modo invalido",
                    "invalid mode");
                continue;
            }

            if (!TryBatchRange(fields.ElementAtOrDefault(3) ?? "", out int min, out int? max))
            {
                RejectBatchRow(output, log, lineNumber, amountText, english ? "invalid range" : "rango invalido",
                    "invalid range");
                continue;
            }

            if (!BigIntArithmetic.TryParseNonnegative(amountText, out BigInteger amount))
            {
                RejectBatchRow(output, log, lineNumber, amountText, english ? "invalid amount" : "monto invalido",
                    "invalid amount");
                continue;
            }

            string name = MapCurrency(fields.ElementAtOrDefault(1) ?? "");
            CurrencyData? currency = repository.LoadCurrency(name);
            if (currency is null || !JsonIo.IsValidCurrency(currency))
            {
                RejectBatchRow(output, log, lineNumber, amountText,
                    english ? "currency not found" : "moneda no encontrada", "currency not found");
                continue;
            }

            EnhancedChangeEngine.Answer? answer;
            try
            {
                answer = EnhancedChangeEngine.Compute(amount, currency.Denominations,
                    mode == "a" ? null : currency.Stock, min, max);
            }
            catch (ArgumentException)
            {
                RejectBatchRow(output, log, lineNumber, amountText, english ? "invalid range" : "rango invalido",
                    "invalid range");
                continue;
            }
            catch (NotSupportedException)
            {
                RejectBatchRow(output, log, lineNumber, amountText,
                    english ? "range too large" : "rango demasiado grande", "range too large");
                continue;
            }
            if (answer is null)
            {
                CsvIo.WriteRow(output, "", name, amountText, "NO", english ? "no solution" : "sin solucion");
                DiagnosticLogger.Write(log, "no solution at line " + lineNumber);
                continue;
            }

            // Preserve the established first-eight-denomination contract
            // without truncating arbitrary-precision integers.
            string details = string.Join("", currency.Denominations.Take(8)
                .Select((denomination, i) => denomination.ToString(CultureInfo.InvariantCulture) + ":" +
                    answer.Counts[i].ToString(CultureInfo.InvariantCulture) + ";"));
            CsvIo.WriteRow(output, "", name, amountText,
                "OK total=" + answer.TotalCoins.ToString(CultureInfo.InvariantCulture), details);
            DiagnosticLogger.Write(log, "OK at line " + lineNumber);
        }

        output.Flush();
    }
}
