using System.Numerics;

namespace ProgVorazCs.Core;

public sealed class CurrencyRepository
{
    private readonly string monedasPath;
    private readonly string stockPath;

    public CurrencyRepository(string dataRoot)
    {
        monedasPath = Path.Combine(dataRoot, "monedas.txt");
        stockPath = Path.Combine(dataRoot, "stock.txt");
    }

    public IReadOnlyList<string> LoadCurrencyNames()
    {
        List<string> tokens = ReadTokens(monedasPath);
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        List<string> names = [];

        foreach (string token in tokens)
        {
            if (StockTextReader.IsDigits(token))
            {
                continue;
            }

            if (seen.Add(token))
            {
                names.Add(token);
            }
        }

        return names;
    }

    public List<BigInteger>? LoadDenominations(string currencyName)
    {
        return LoadCurrencyNumbers(monedasPath, currencyName, convertMinusOneToZero: false);
    }

    public List<BigInteger>? LoadStock(string currencyName)
    {
        return LoadCurrencyNumbers(stockPath, currencyName, convertMinusOneToZero: true);
    }

    internal static bool AreValidDenominations(IReadOnlyList<BigInteger>? denominations)
    {
        if (denominations is null || denominations.Count == 0)
            return false;

        for (int i = 0; i < denominations.Count; ++i)
        {
            if (denominations[i] <= 0 ||
                i > 0 && denominations[i - 1] <= denominations[i])
                return false;
        }

        return true;
    }

    internal static bool AreValidVectors(IReadOnlyList<BigInteger>? denominations,
        IReadOnlyList<BigInteger>? stock)
    {
        return AreValidDenominations(denominations) &&
            stock is not null &&
            denominations!.Count == stock.Count &&
            stock.All(value => value >= 0);
    }

    public bool UpdateStock(string currencyName, IReadOnlyList<BigInteger> stock)
    {
        int count = LoadDenominations(currencyName)?.Count ?? 0;
        return StockLedger.Replace(stockPath, currencyName, count, stock);
    }

    /// <summary>
    /// Descontar piezas de la última versión persistida sin permitir saldos negativos.
    /// Todos los procesos C# cooperantes utilizan el mismo bloqueo.
    /// </summary>
    public bool TryConsumeStock(string currencyName, IReadOnlyList<BigInteger> consumed,
        out List<BigInteger> updated)
    {
        int count = LoadDenominations(currencyName)?.Count ?? 0;
        return StockLedger.Consume(stockPath, currencyName, count, consumed, out updated);
    }

    public bool TryAdjustStock(string currencyName, int index, BigInteger delta, bool add,
        out List<BigInteger> updated)
    {
        int count = LoadDenominations(currencyName)?.Count ?? 0;
        return StockLedger.Adjust(stockPath, currencyName, count, index, delta, add, out updated);
    }

    /// <summary>
    /// Apply a complete denomination vector under the shared stock lock.
    /// No partial update is published when any quantity is invalid.
    /// </summary>
    public bool TryAdjustStockBatch(string currencyName, IReadOnlyList<BigInteger> deltas,
        bool add, out List<BigInteger> updated)
    {
        int count = LoadDenominations(currencyName)?.Count ?? 0;
        return StockLedger.AdjustBatch(stockPath, currencyName, count, deltas, add, out updated);
    }

    public bool TryExchangeStock(string currencyName,
        IReadOnlyList<BigInteger> received, IReadOnlyList<BigInteger> returned,
        out List<BigInteger> updated)
    {
        updated = [];
        List<BigInteger>? denominations = LoadDenominations(currencyName);
        if (!AreValidDenominations(denominations) ||
            !AreValidVectors(denominations, received) ||
            !AreValidVectors(denominations, returned))
            return false;

        // Enforce equal monetary value in the repository itself, including
        // callers that bypass the SpecificExchange UI/service facade.
        BigInteger incoming = BigIntArithmetic.MonetaryValue(denominations, received);
        BigInteger outgoing = BigIntArithmetic.MonetaryValue(denominations, returned);
        if (incoming != outgoing) return false;

        return StockLedger.Exchange(stockPath, currencyName,
            () => LoadDenominations(currencyName), received, returned, out updated);
    }

    public CurrencyData? LoadCurrency(string currencyName)
    {
        List<BigInteger>? denominations = LoadDenominations(currencyName);
        List<BigInteger>? stock = LoadStock(currencyName);
        if (!AreValidVectors(denominations, stock))
        {
            return null;
        }

        return new CurrencyData
        {
            Name = currencyName,
            Denominations = denominations,
            Stock = stock,
        };
    }

    private static List<string> ReadTokens(string path)
    {
        // Replacing stock.txt is atomic, but Windows may deny an unrelated
        // read-open for a few milliseconds if the replace is underway.
        // Read all lines and close the handle before returning any tokens.
        string[] lines = [];
        bool obtained = false;
        for (int attempt = 0; attempt < 1000; attempt++)
        {
            try
            {
                lines = File.ReadAllLines(path);
                obtained = true;
                break;
            }
            catch (FileNotFoundException) when (OperatingSystem.IsWindows() &&
                attempt < 999)
            {
                Thread.Sleep(10);
            }
            catch (IOException ex) when (OperatingSystem.IsWindows() &&
                attempt < 999 && (ex.HResult & 0xFFFF) is 5 or 32 or 33)
            {
                Thread.Sleep(10);
            }
            catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows() &&
                attempt < 999)
            {
                // Win32 replacement can manifest as UnauthorizedAccessException
                // rather than IOException while a writer swaps stock.txt.
                // Retry the read only; never replay a completed transaction.
                Thread.Sleep(10);
            }
        }
        if (!obtained) return [];
        List<string> tokens = [];
        foreach (string line in lines)
            tokens.AddRange(line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return tokens;
    }

    private static List<BigInteger>? LoadCurrencyNumbers(string path, string currencyName, bool convertMinusOneToZero)
    {
        return StockTextReader.ReadCurrency(ReadTokens(path), currencyName, convertMinusOneToZero);
    }
}
