using System.Globalization;
using System.Numerics;
using ProgVorazCs.Core;

internal static class StockPrecisionTests
{
    private static void Check(bool condition, string error)
    {
        if (!condition)
            throw new Exception("Stock precision: " + error);
    }

    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "stock-precision-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            var repository = new CurrencyRepository(root);
            string denominations = Path.Combine(root, "monedas.txt");
            string stock = Path.Combine(root, "stock.txt");
            string snapshot = Path.Combine(root, "candidate.txt");

            foreach (int digits in new[] { 254, 255, 256, 1024, 4096 })
            {
                string text = "1" + new string('9', digits - 1);
                BigInteger amount = BigInteger.Parse(text, CultureInfo.InvariantCulture);
                File.WriteAllText(denominations, $"euro\n{text}\n1\nother\n2\n");
                File.WriteAllText(stock, $"euro\n{text}\n7\nother\n3\n");

                Check(repository.LoadDenominations("euro")?.SequenceEqual([amount, 1]) == true,
                    $"denominations, {digits} digits");
                Check(repository.LoadStock("euro")?.SequenceEqual([amount, 7]) == true,
                    $"load, {digits} digits");
                Check(repository.TryAdjustStock("euro", 1, 1, true, out var updated) &&
                    updated.SequenceEqual([amount, 8]), $"increment, {digits} digits");
                Check(repository.LoadStock("euro")?.SequenceEqual([amount, 8]) == true &&
                    repository.LoadStock("other")?.SequenceEqual([new BigInteger(3)]) == true,
                    $"persisted records, {digits} digits");
            }

            File.WriteAllText(denominations, "euro\n5\n1\nother\n2\n");
            foreach (string invalid in new[]
            {
                "euro\n7\nother\n3\n",
                "euro\n7\n8\n9\nother\n3\n",
                "euro\n" + new string('9', 4097) + "\n7\nother\n3\n",
            })
            {
                File.WriteAllText(stock, invalid);
                byte[] original = File.ReadAllBytes(stock);
                Check(!repository.UpdateStock("euro", [1, 0]), "invalid record accepted");
                Check(original.SequenceEqual(File.ReadAllBytes(stock)), "invalid record changed");
            }
            Check(repository.LoadStock("euro") is null, "oversized record loaded");

            File.WriteAllText(stock, "euro\n7\n8\nother\n3\n");
            byte[] before = File.ReadAllBytes(stock);
            BigInteger tooLarge = BigInteger.Pow(10, 4096);
            Check(!repository.UpdateStock("euro", [tooLarge, 0]), "oversized write accepted");
            Check(before.SequenceEqual(File.ReadAllBytes(stock)), "rejected write changed stock");
            File.WriteAllText(snapshot, $"euro\n{tooLarge}\n7\nother\n3\n");
            bool rejected = false;
            try { new PortableServices(root).Restore(snapshot); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && before.SequenceEqual(File.ReadAllBytes(stock)), "oversized snapshot");
        }
        finally
        {
            Directory.Delete(root, true);
        }
        Console.WriteLine("Stock precision verified: 254, 255, 256, 1024 and 4096 decimal digits.");
    }
}
