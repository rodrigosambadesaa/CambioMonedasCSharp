using System.Numerics;
using ProgVorazCs.Core;

internal static class MonetaryVectorTests
{
    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    public static void Run()
    {
        BigInteger enormousDenomination = BigInteger.Pow(10, 1000);
        Check(BigIntArithmetic.MonetaryValue([enormousDenomination, 1],
            [enormousDenomination, 7]) == BigInteger.Pow(10, 2000) + 7,
            "BigInt monetary vector remains exact");
        Check(BigIntArithmetic.MonetaryValue([5, 2, 1], [0, 0, 0]).IsZero,
            "BigInt zero monetary vector");
        foreach (var invalidVector in new (BigInteger[] Denominations, BigInteger[] Counts)[]
        {
            ([], []), ([5, 1], [1]), ([0], [1]), ([0], [0]), ([-1], [1]), ([1], [-1])
        })
        {
            bool rejected = false;
            try
            {
                BigIntArithmetic.MonetaryValue(invalidVector.Denominations, invalidVector.Counts);
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            Check(rejected, "BigInt rejects invalid monetary vector");
        }
        Check(BigIntArithmetic.PieceCount([BigInteger.Pow(10, 50), 3, 2]) == BigInteger.Pow(10, 50) + 5,
            "exact piece count");
        Check(BigIntArithmetic.PieceCount([0, 0, 0]).IsZero, "zero piece count");
        foreach (BigInteger[] invalid in new BigInteger[][] { [], [1, -1] })
        {
            bool rejected = false;
            try { BigIntArithmetic.PieceCount(invalid); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "invalid piece vector rejected");
        }
        Console.WriteLine("MonetaryVectorTests contract passed.");
    }
}
