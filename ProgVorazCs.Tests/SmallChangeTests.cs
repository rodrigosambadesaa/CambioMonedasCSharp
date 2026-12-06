using System.Numerics;
using ProgVorazCs.Core;

internal static class SmallChangeTests
{
    public static void Run()
    {
        BigInteger[] denominations = [8, 4, 8], stock = [1, 2, 0];
        void Expect(BigInteger amount, int minimum, int? maximum, bool nearest,
            BigInteger? covered, BigInteger[]? counts)
        {
            var answer = EnhancedChangeEngine.Compute(amount, denominations, stock,
                minimum, maximum, nearest);
            if (covered is null ? answer is not null :
                answer is null || answer.Covered != covered || !answer.Counts.SequenceEqual(counts!))
                throw new Exception("Short change regression: " + amount);
        }

        Expect(8, 0, 2, true, 8, [1, 0, 0]);
        Expect(8, 2, 2, false, 8, [0, 2, 0]);
        Expect(16, 2, 2, false, null, null);
        Expect(16, 2, 2, true, 12, [1, 1, 0]);
        Expect(0, 0, 2, false, 0, [0, 0, 0]);
        Expect(0, 0, 2, true, null, null);
        denominations = [3];
        stock = [BigInteger.Parse("400000000000000000000000000000")];
        BigInteger huge = BigInteger.Parse("999999999999999999999999999999");
        Expect(huge, 0, null, false, huge, [huge / 3]);
        Expect(huge, 3, 4, true, 12, [4]);
        Expect(huge, 3, 4, false, null, null);
        Console.WriteLine("Shared short change boundary cases passed.");
    }
}
