using System.Numerics;
using Answer = ProgVorazCs.Core.EnhancedChangeEngine.Answer;

namespace ProgVorazCs.Core;

/// <summary>Closed-form and exhaustive short change plans, independent of amount magnitude.</summary>
internal static class SmallChangeEngine
{
    // Inputs are validated by EnhancedChangeEngine before dispatch.
    internal static Answer? SingleDenomination(BigInteger amount, BigInteger denomination,
        BigInteger? stock, int minCoins, int? maxCoins, bool nearest)
    {
        BigInteger count = amount / denomination;
        if (stock.HasValue)
            count = BigInteger.Min(count, stock.Value);
        if (maxCoins.HasValue)
            count = BigInteger.Min(count, maxCoins.Value);
        BigInteger covered = count * denomination;
        if (count < minCoins || nearest && covered.IsZero || !nearest && covered != amount)
            return null;
        return new Answer(covered, [count]);
    }

    // At most one or two pieces. Ties prefer fewer pieces, then input order.
    internal static Answer? ShortPlan(BigInteger amount, IReadOnlyList<BigInteger> denominations,
        IReadOnlyList<BigInteger>? stock, int minimum, int maximum, bool nearest)
    {
        BigInteger best = BigInteger.Zero;
        int first = -1, second = -1;
        if (minimum <= 1)
        {
            for (int i = 0; i < denominations.Count; ++i)
            {
                if (denominations[i] <= amount && denominations[i] > best &&
                    (stock is null || stock[i] >= 1))
                {
                    best = denominations[i];
                    first = i;
                }
            }
        }

        if (maximum == 2)
        {
            for (int i = 0; i < denominations.Count; ++i)
            {
                if (stock is not null && stock[i] < 1)
                    continue;
                for (int j = i; j < denominations.Count; ++j)
                {
                    if (stock is not null && stock[j] < (i == j ? 2 : 1))
                        continue;
                    BigInteger sum = denominations[i] + denominations[j];
                    if (sum <= amount && sum > best)
                    {
                        best = sum;
                        first = i;
                        second = j;
                    }
                }
            }
        }

        if (first < 0 || !nearest && best != amount)
            return null;
        BigInteger[] counts = new BigInteger[denominations.Count];
        counts[first]++;
        if (second >= 0)
            counts[second]++;
        return new Answer(best, counts);
    }
}
