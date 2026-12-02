using System.Globalization;
using System.Text.Json;

namespace ProgVorazCs.Core;

/// <summary>Stock JSON contract corresponding to json_io.c in the C reference.</summary>
public static class JsonIo
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true
    };

    // Validate the same snapshot that will be serialized. A second load can
    // observe a different concurrent stock transaction or a removed currency.
    public static bool IsValidCurrency(CurrencyData? currency)
    {
        if (currency is null || currency.Denominations.Count == 0 ||
            currency.Denominations.Count != currency.Stock.Count)
            return false;

        for (int i = 0; i < currency.Denominations.Count; i++)
        {
            if (currency.Denominations[i] <= 0 || currency.Stock[i] < 0)
                return false;

            if (i != 0 && currency.Denominations[i - 1] <= currency.Denominations[i])
                return false;
        }

        return true;
    }

    // Match the native C export's portable identifier grammar. Reject names
    // that cannot be represented consistently by the shared data format.
    private static bool IsPortableCurrencyName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return false;

        foreach (char character in name)
        {
            if (!(character is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
                  or >= '0' and <= '9' or '_'))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Export only valid currencies. Denominations and quantities remain
    /// strings so JSON readers cannot silently truncate arbitrary precision.
    /// </summary>
    public static string ExportStock(CurrencyRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        var entries = new List<object>();

        foreach (string name in repository.LoadCurrencyNames())
        {
            CurrencyData? currency = repository.LoadCurrency(name);
            if (!IsValidCurrency(currency) || currency is null ||
                !IsPortableCurrencyName(currency.Name))
                continue;

            entries.Add(new
            {
                nombre = currency.Name,
                denominaciones = currency.Denominations
                    .Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray(),
                stock = currency.Stock
                    .Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray()
            });
        }

        return JsonSerializer.Serialize(new { monedas = entries }, Options);
    }
}
