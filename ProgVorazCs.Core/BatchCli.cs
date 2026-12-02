using System.Globalization;
using System.Numerics;

namespace ProgVorazCs.Core;

/// <summary>Batch CSV processing, corresponding to batch_cli.c in the C reference.</summary>
public sealed partial class PortableServices
{
    public void RunBatch(TextReader input, TextWriter output, bool english = false, TextWriter? log = null)
    {
        CsvIo.WriteHeader(output, english);
        bool first = true;
        string? line;
        while ((line = input.ReadLine()) != null)
        {
            string[] fields = line.Split(',', 4).Select(s => s.Trim()).ToArray();
            if (first && fields[0].Equals("mode", StringComparison.OrdinalIgnoreCase)
                || first && fields[0].Equals("modo", StringComparison.OrdinalIgnoreCase))
            { first = false; continue; }
            first = false;
            if (string.IsNullOrWhiteSpace(line)) continue;
            string mode = (fields.ElementAtOrDefault(0) ?? "a").ToLowerInvariant();
            if (mode.Length == 0) mode = "a";
            string name = MapCurrency(fields.ElementAtOrDefault(1) ?? "");
            string amountText = fields.ElementAtOrDefault(2) ?? "0";
            string rangeText = fields.ElementAtOrDefault(3) ?? "";
            if (!BigInteger.TryParse(amountText, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
            {
                CsvIo.WriteRow(output, "", "", amountText, "ERROR", english ? "invalid amount" : "monto invalido");
                DiagnosticLogger.Write(log, "invalid amount: " + amountText);
                continue;
            }
            if (mode is not ("a" or "b" or "c"))
            {
                CsvIo.WriteRow(output, "", "", amountText, "ERROR", english ? "invalid mode" : "modo invalido");
                DiagnosticLogger.Write(log, "invalid mode: " + mode);
                continue;
            }
            CurrencyData? currency = repository.LoadCurrency(name);
            if (currency is null || !Validate(name))
            {
                CsvIo.WriteRow(output, "", "", amountText, "ERROR", english ? "currency not found" : "moneda no encontrada");
                DiagnosticLogger.Write(log, "currency not found: " + name);
                continue;
            }
            int min = 0;
            int? max = null;
            if (rangeText.Length != 0)
            {
                bool exact = rangeText.StartsWith("=", StringComparison.Ordinal);
                string specification = exact ? rangeText[1..] : rangeText;
                string[] limits = specification.Split('-', 2);
                bool validLower = int.TryParse(limits[0], NumberStyles.None,
                    CultureInfo.InvariantCulture, out int lower);
                bool validUpper = limits.Length == 1 ||
                    int.TryParse(limits[1], NumberStyles.None,
                        CultureInfo.InvariantCulture, out int _);
                if (!validLower || !validUpper || exact && limits.Length != 1)
                {
                    CsvIo.WriteRow(output, "", name, amountText, "ERROR", english ? "invalid range" : "rango invalido");
                    continue;
                }
                if (limits.Length == 2)
                {
                    // Both values were parsed above; neither may be negative or inverted.
                    int upper = int.Parse(limits[1], NumberStyles.None,
                        CultureInfo.InvariantCulture);
                    if (lower > upper)
                    {
                        CsvIo.WriteRow(output, "", name, amountText, "ERROR", english ? "invalid range" : "rango invalido");
                        continue;
                    }
                    min = lower;
                    max = upper;
                }
                else
                {
                    max = lower;
                    if (exact) min = lower;
                }
            }

            EnhancedChangeEngine.Answer? answer;
            try
            {
                answer = EnhancedChangeEngine.Compute(amount, currency.Denominations,
                    mode.Equals("b", StringComparison.OrdinalIgnoreCase) ||
                    mode.Equals("c", StringComparison.OrdinalIgnoreCase) ? currency.Stock : null, min, max);
            }
            catch (ArgumentException)
            {
                CsvIo.WriteRow(output, "", name, amountText, "ERROR", english ? "invalid range" : "rango invalido");
                continue;
            }
            catch (NotSupportedException)
            {
                CsvIo.WriteRow(output, "", name, amountText, "ERROR", english ? "range too large" : "rango demasiado grande");
                continue;
            }
            if (answer is null)
            {
                CsvIo.WriteRow(output, "", name, amountText, "NO", english ? "no solution" : "sin solucion");
                continue;
            }
            string details = string.Join("", currency.Denominations.Take(8)
                .Select((denomination, i) => denomination + ":" + answer.Counts[i] + ";"));
            CsvIo.WriteRow(output, "", name, amountText, "OK total=" + answer.TotalCoins, details);
        }
    }

}
