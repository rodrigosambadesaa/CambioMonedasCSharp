using System.Globalization;
using System.Numerics;

namespace ProgVorazCs.Core;

/// <summary>Read-only complete-vector preview protocol shared with the native ports.</summary>
public static class ChangePreview
{
    private static bool ValidKey(string key) =>
        key.Length > 0 && key.All(c => c is >= 'a' and <= 'z'
            or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_');

    private static bool TryCount(string text, out int result)
    {
        result = 0;
        if (text.Length == 0) return false;
        foreach (char character in text)
        {
            if (character is < '0' or > '9') return false;
            int digit = character - '0';
            if (result > (int.MaxValue - digit) / 10) return false;
            result = result * 10 + digit;
        }
        return true;
    }

    private static string Number(BigInteger value) =>
        value.ToString(CultureInfo.InvariantCulture);

    // Args include --preview-change, currency, amount, mode, min, max.
    // Preview uses a single loaded currency and never modifies its ledger.
    public static int Run(string[] args, CurrencyRepository repository,
        TextWriter output, TextWriter errors)
    {
        try
        {
            if (args.Length != 6 || args[0] != "--preview-change" ||
                !ValidKey(args[1]) ||
                !BigIntArithmetic.TryParseNonnegative(args[2], out BigInteger amount) ||
                args[3] is not ("limited" or "unlimited") ||
                !TryCount(args[4], out int minimum))
                throw new ArgumentException("Invalid change preview arguments.");

            int? maximum = null;
            if (args[5] != "unbounded")
            {
                if (!TryCount(args[5], out int upper) || upper < minimum)
                    throw new ArgumentException("Invalid change preview range.");
                maximum = upper;
            }

            CurrencyData? currency = repository.LoadCurrency(args[1]);
            if (currency is null || !JsonIo.IsValidCurrency(currency))
                throw new InvalidDataException("Invalid currency inventory.");

            bool limited = args[3] == "limited";
            IReadOnlyList<BigInteger>? physical = limited ? currency.Stock : null;
            EnhancedChangeEngine.Answer? answer = EnhancedChangeEngine.Compute(amount,
                currency.Denominations, physical, minimum, maximum);
            bool exact = answer is not null;
            if (answer is null)
                answer = EnhancedChangeEngine.Compute(amount, currency.Denominations,
                    physical, minimum, maximum, nearest: true);
            if (answer is null)
            {
                output.WriteLine("NONE");
                output.Flush();
                return 0;
            }

            if (answer.Counts.Length != currency.Denominations.Count)
                throw new InvalidDataException("Invalid solver vector length.");
            BigInteger total = BigInteger.Zero, pieces = BigInteger.Zero;
            for (int i = 0; i < answer.Counts.Length; ++i)
            {
                if (answer.Counts[i] < 0 || (limited && answer.Counts[i] > currency.Stock[i]))
                    throw new InvalidDataException("Invalid solver quantity.");
                total += currency.Denominations[i] * answer.Counts[i];
                pieces += answer.Counts[i];
            }

            if (total != answer.Covered || total > amount || exact != (total == amount) ||
                pieces < minimum || (maximum.HasValue && pieces > maximum.Value))
                throw new InvalidDataException("Invalid solver result.");

            output.WriteLine(exact ? "EXACT" : "NEAR");
            output.WriteLine(Number(total));
            for (int i = 0; i < answer.Counts.Length; ++i)
                output.WriteLine(Number(currency.Denominations[i]) + ":" +
                    Number(answer.Counts[i]) + ":" + Number(currency.Stock[i]));
            output.Flush();
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or
            InvalidOperationException or UnauthorizedAccessException or NotSupportedException or OverflowException)
        {
            errors.WriteLine("Invalid change preview or resource failure: " + ex.Message);
            return 1;
        }
    }
}
