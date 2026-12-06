using System.Numerics;
using ProgVorazCs.Core;

internal static class DynamicChangeTests
{
    public static void Run()
    {
        BigInteger[] values = [4, 3, 1], stock = [10, 100000, 100000];
        void Expect(int amount, BigInteger[]? limits, int? maximum, bool nearest,
            int? covered, BigInteger[]? counts)
        {
            var answer = EnhancedChangeEngine.Compute(amount, values, limits, 0, maximum, nearest);
            if (covered is null ? answer is not null :
                answer is null || answer.Covered != covered || !answer.Counts.SequenceEqual(counts!))
                throw new Exception("Minimum dynamic programming regression: " + amount);
        }

        Expect(49999, null, null, false, 49999, [12499, 1, 0]);
        Expect(49999, null, 10000, true, 40000, [10000, 0, 0]);
        Expect(49999, stock, null, false, 49999, [10, 16653, 0]);
        Expect(49999, stock, 10000, true, 30010, [10, 9990, 0]);
        Expect(49999, stock, 10000, false, null, null);
        Expect(0, stock, 0, false, 0, [0, 0, 0]);
        Expect(0, stock, 0, true, null, null);
        Console.WriteLine("Minimum DP: bounded, unlimited, exact and nearest passed.");
    }
}
