using System.Globalization;
using System.Numerics;

namespace ProgVorazCs.Core;

/// <summary>
/// Persisted inventory contract shared with stock_text_reader.h.
/// BigInteger arithmetic itself remains unrestricted; only ledger records
/// must fit the native readers to prevent cross-language data loss.
/// </summary>
internal static class StockTextReader
{
    public const int MaxRecordLength = 4096;
    public const int MaxDenominations = 64;

    public static bool IsBounded(string text)
    {
        return text.Length <= MaxRecordLength && !text.Contains('\0');
    }

    public static bool IsDigits(string text)
    {
        return text.Length != 0 && text.All(c => c is >= '0' and <= '9');
    }

    public static bool TryParseQuantity(string token, bool legacyZero, out BigInteger value)
    {
        value = BigInteger.Zero;
        if (!IsBounded(token))
            return false;

        if (legacyZero && token == "-1")
            return true;

        return IsDigits(token) &&
            BigInteger.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    public static List<BigInteger>? ReadCurrency(IEnumerable<string> tokens, string name,
        bool legacyZero)
    {
        string target = TextKey.Normalize(name);
        bool selected = false;
        List<BigInteger> values = [];

        foreach (string token in tokens)
        {
            if (!IsBounded(token))
                return null;

            if (!selected)
            {
                selected = TextKey.Normalize(token) == target;
                continue;
            }

            if (!TryParseQuantity(token, legacyZero, out BigInteger quantity))
                break;

            if (values.Count >= MaxDenominations)
                return null;

            values.Add(quantity);
        }

        return selected && values.Count > 0 ? values : null;
    }

    public static string? EncodeQuantity(BigInteger quantity)
    {
        if (quantity.Sign < 0)
            return null;

        string text = quantity.IsZero ? "-1" : quantity.ToString(CultureInfo.InvariantCulture);
        return IsBounded(text) ? text : null;
    }
}
