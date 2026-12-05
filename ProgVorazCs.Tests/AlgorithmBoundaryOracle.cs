using System.Numerics;
using ProgVorazCs.Core;

// Independent exhaustive reference oracle, matching the native test module.
internal static class AlgorithmBoundaryOracle
{
    private static void Check(bool condition, string reason)
    {
        if (!condition)
        {
            throw new Exception(reason);
        }
    }

    public static void Run()
    {
        NativeBoundaryParity();
        ExhaustiveDifferential();
    }

    // Oráculo independiente por enumeración exhaustiva de combinaciones.
    // Contrasta la DP, el inventario, el rango de piezas y el importe cercano.
    private static (int Covered, int Pieces)? Oracle(int amount, int[] denominations,
        int[]? stock, int minCoins, int? maxCoins, bool nearest)
    {
        int bestAmount = -1;
        int bestPieces = int.MaxValue;
        void Search(int index, int covered, int pieces)
        {
            if (covered > amount || maxCoins.HasValue && pieces > maxCoins.Value) return;
            if (index == denominations.Length)
            {
                if (pieces < minCoins || covered == 0 && nearest ||
                    !nearest && covered != amount) return;
                if (covered > bestAmount || covered == bestAmount && pieces < bestPieces)
                {
                    bestAmount = covered;
                    bestPieces = pieces;
                }
                return;
            }
            int limit = (amount - covered) / denominations[index];
            if (stock is not null) limit = Math.Min(limit, stock[index]);
            for (int count = 0; count <= limit; ++count)
                Search(index + 1, covered + count * denominations[index], pieces + count);
        }
        Search(0, 0, 0);
        return bestAmount < 0 ? null : (bestAmount, bestPieces);
    }

    private static void ExhaustiveDifferential()
    {
        Random random = new(0xC0FFEE);
        for (int iteration = 0; iteration < 80; ++iteration)
        {
            int count = random.Next(2, 6);
            int[] denominations = Enumerable.Range(1, 10).OrderBy(_ => random.Next())
                .Take(count).OrderDescending().ToArray();
            int[] stock = Enumerable.Range(0, count).Select(_ => random.Next(0, 4)).ToArray();
            int amount = random.Next(0, 25);

            foreach (bool limited in new[] { false, true })
            {
                int[]? actualStock = limited ? stock : null;
                foreach (var cfg in new[] {
                    (Min:0, Max:(int?)null, Near:false),
                    (Min:2, Max:(int?)4, Near:false),
                    (Min:1, Max:(int?)6, Near:true)
                })
                {
                    var reference = Oracle(amount, denominations, actualStock, cfg.Min, cfg.Max, cfg.Near);
                    var answer = EnhancedChangeEngine.Compute(amount,
                        denominations.Select(x => (BigInteger)x).ToArray(),
                        actualStock?.Select(x => (BigInteger)x).ToArray(),
                        cfg.Min, cfg.Max, cfg.Near);
                    Check((reference is not null) == (answer is not null),
                        $"Diferencial existencia iter={iteration}, cantidad={amount}, limitado={limited}");
                    if (answer is null || reference is null) continue;
                    Check(answer.Covered == reference.Value.Covered
                        && answer.TotalCoins == reference.Value.Pieces,
                        $"Diferencial optimizacion iter={iteration}, cantidad={amount}, limitado={limited}");
                    Check(answer.Counts.Zip(denominations,
                        (pieces, value) => pieces * value).Aggregate(BigInteger.Zero, (a, b) => a+b)
                        == answer.Covered, "Diferencial reconstruccion de valor");
                    if (actualStock is not null)
                        Check(answer.Counts.Zip(actualStock, (a, b) => a <= b).All(x => x),
                            "Diferencial exceso de stock");
                }
            }
        }
    }

    // Same deterministic 14,008 scenarios as tests/test_algorithm_boundary_oracle.c
    // in the reference C project. Verify optimality independently by enumeration.
    private static void NativeBoundaryParity()
    {
        int checkedCases = 0;
        int[] stocks = [2, 3, 4];
        for (int a = 1; a <= 5; ++a)
        for (int b = 1; b <= 5; ++b)
        for (int c = 1; c <= 5; ++c)
        {
            int[] values = [a, b, c];
            for (int amount = 0; amount <= 18; ++amount)
            for (int mode = 0; mode < 6; ++mode)
            {
                bool nearest = mode >= 4;
                if (nearest && amount == 0) continue;
                int minimum = mode is 2 or 3 ? 1 : 0;
                int maximum = mode >= 2 ? 4 : amount;
                int[]? stock = mode % 2 == 1 ? stocks : null;
                var expected = Oracle(amount, values, stock, minimum, maximum, nearest);
                var actual = EnhancedChangeEngine.Compute(amount,
                    values.Select(x => (BigInteger)x).ToArray(),
                    stock?.Select(x => (BigInteger)x).ToArray(),
                    minimum, mode < 2 ? null : maximum, nearest);
                string label = $"native oracle mode={mode}, denominations={a},{b},{c}, amount={amount}";
                Check((actual is null) == (expected is null), label + ": existence");
                if (actual is not null && expected is not null)
                {
                    Check(actual.Counts.Length == values.Length, label + ": count vector length");
                    Check(actual.Counts.All(x => x >= 0), label + ": nonnegative counts");
                    Check(actual.Covered == expected.Value.Covered &&
                        actual.TotalCoins == expected.Value.Pieces, label + ": optimum");
                    Check(actual.Counts.Zip(values, (pieces, value) => pieces * value)
                        .Aggregate(BigInteger.Zero, (sum, value) => sum + value) == actual.Covered,
                        label + ": reconstructed total");
                    if (stock is not null)
                        Check(actual.Counts.Zip(stock, (pieces, limit) => pieces <= limit).All(x => x),
                            label + ": stock");
                }
                ++checkedCases;
            }
        }

        // The eight boundary cases shared with the native C and C++ engines.
        void Boundary(int amount, int[] values, int[]? stock, int minimum, int? maximum,
            bool nearest, int covered, int count)
        {
            var actual = EnhancedChangeEngine.Compute(amount,
                values.Select(x => (BigInteger)x).ToArray(),
                stock?.Select(x => (BigInteger)x).ToArray(), minimum, maximum, nearest);
            Check(actual is not null && actual.Covered == covered && actual.TotalCoins == count,
                "native threshold parity");
            Check(actual!.Counts.Zip(values, (pieces, value) => pieces * value)
                .Aggregate(BigInteger.Zero, (sum, value) => sum + value) == covered,
                "native threshold reconstruction");
            if (stock is not null)
                Check(actual.Counts.Zip(stock, (pieces, limit) => pieces <= limit).All(x => x),
                    "native threshold stock");
            ++checkedCases;
        }
        Boundary(50002, [4, 3, 1], null, 0, null, false, 50002, 12501);
        Boundary(50002, [4, 3, 1], [20000, 20000, 20000], 0, null, false, 50002, 12501);
        Boundary(50001, [50001], null, 1, 1, false, 50001, 1);
        Boundary(50001, [50001], [1], 1, 1, false, 50001, 1);
        Boundary(50001, [1], null, 0, 1, true, 1, 1);
        Boundary(50001, [1], [50001], 0, 1, true, 1, 1);
        Boundary(50001, [50000], null, 0, 1, true, 50000, 1);
        Boundary(50001, [50000], [1], 0, 1, true, 50000, 1);
        Check(checkedCases == 14008, "native boundary oracle scenario count");
        Console.WriteLine($"Native boundary audit: {checkedCases} scenarios passed.");
    }
}
