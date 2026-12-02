using System.Globalization;
using System.Numerics;

namespace ProgVorazCs.Core;

/// <summary>Batch CSV processing, corresponding to batch_cli.c in the C reference.</summary>
public sealed partial class PortableServices
{
    public void RunBatch(TextReader input, TextWriter output, bool english = false, TextWriter? log = null)
    {
        output.WriteLine(english ? "mode,currency,amount,result,note" : "modo,moneda,monto,resultado,nota");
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
                WriteRow(output, "", "", amountText, "ERROR", english ? "invalid amount" : "monto invalido");
                log?.WriteLine("invalid amount: " + amountText);
                continue;
            }
            if (mode is not ("a" or "b" or "c"))
            {
                WriteRow(output, "", "", amountText, "ERROR", english ? "invalid mode" : "modo invalido");
                log?.WriteLine("invalid mode: " + mode);
                continue;
            }
            CurrencyData? currency = repository.LoadCurrency(name);
            if (currency is null || !Validate(name))
            {
                WriteRow(output, "", "", amountText, "ERROR", english ? "currency not found" : "moneda no encontrada");
                log?.WriteLine("currency not found: " + name);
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
                    WriteRow(output, "", name, amountText, "ERROR", "rango invalido");
                    continue;
                }
                if (limits.Length == 2)
                {
                    // Both values were parsed above; neither may be negative or inverted.
                    int upper = int.Parse(limits[1], NumberStyles.None,
                        CultureInfo.InvariantCulture);
                    if (lower > upper)
                    {
                        WriteRow(output, "", name, amountText, "ERROR", "rango invalido");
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
                WriteRow(output, "", name, amountText, "ERROR", "rango invalido");
                continue;
            }
            catch (NotSupportedException)
            {
                WriteRow(output, "", name, amountText, "ERROR", "rango demasiado grande");
                continue;
            }
            if (answer is null)
            {
                WriteRow(output, "", name, amountText, "NO", english ? "no solution" : "sin solucion");
                continue;
            }
            string details = string.Join("", currency.Denominations.Take(8)
                .Select((denomination, i) => denomination + ":" + answer.Counts[i] + ";"));
            WriteRow(output, "", name, amountText, "OK total=" + answer.TotalCoins, details);
        }
    }

    private static void WriteRow(TextWriter output, params string[] values)
    {
        output.WriteLine(string.Join(",", values.Select(value =>
        {
            if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            return value;
        })));
    }
}
