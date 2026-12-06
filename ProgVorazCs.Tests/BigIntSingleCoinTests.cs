using System.Numerics;
using ProgVorazCs.Core;

internal static class BigIntSingleCoinTests
{
    private static void Test(string name, string amount, string[] denominations,
        string[]? stock, bool nearest, string? covered, string[]? counts)
    {
        var result = EnhancedChangeEngine.Compute(BigInteger.Parse(amount),
            denominations.Select(BigInteger.Parse).ToArray(),
            stock?.Select(BigInteger.Parse).ToArray(),
            minCoins: nearest ? 0 : 1, maxCoins: 1, nearest: nearest);
        if (counts is null)
        {
            if (result is not null)
                throw new Exception(name + ": unexpected solution");
            return;
        }
        if (result is null || result.Covered != BigInteger.Parse(covered ?? amount) ||
            !result.Counts.SequenceEqual(counts.Select(BigInteger.Parse)))
            throw new Exception(name + ": incorrect one-coin result");
    }

    public static void Run()
    {
        string[] d1 = ["1"], s1 = ["50001"];
        string[] d50000 = ["50000"], d50001 = ["50001"], stockOne = ["1"];
        string[] dMixed = ["50000", "1", "40000"], sMixed = ["1", "50001", "1"];
        string[] one = ["1"], mixed = ["1", "0", "0"];
        string[] dLarge = ["500000", "300000", "1"], sLarge = ["0", "1", "10"];
        string[] dHuge = ["500000000000000000000000001", "1"];

        Test("one-coin exact >50000", "50001", d50001, null, false, null, one);
        Test("one-coin exact stock >50000", "50001", d50001, stockOne, false, null, one);
        Test("closest 1 >50000", "50001", d1, null, true, "1", one);
        Test("closest 1 stock >50000", "50001", d1, s1, true, "1", one);
        Test("closest 50000 >50000", "50001", d50000, null, true, "50000", one);
        Test("closest 50000 stock >50000", "50001", d50000, stockOne, true, "50000", one);
        Test("largest valid denomination chosen", "50001", dMixed, null, true, "50000", mixed);
        Test("largest available in stock", "50001", dMixed, sMixed, true, "50000", mixed);
        Test("large nearest", "700001", dLarge, null, true, "500000", mixed);
        Test("large bounded nearest", "700001", dLarge, sLarge, true, "300000", ["0", "1", "0"]);
        Test("no coin fits", "700001", ["800000", "900000"], null, true, null, null);
        Test("all stock empty", "999999999999999999999999999999", ["500000", "300000"],
            ["0", "0"], true, null, null);
        Test("one exact huge", dHuge[0], dHuge, null, true, dHuge[0], ["1", "0"]);
        Console.WriteLine("BigInt one-coin regression: 13 scenarios passed.");
    }
}
