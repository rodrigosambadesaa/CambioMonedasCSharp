using System.Numerics;
using Answer = ProgVorazCs.Core.EnhancedChangeEngine.Answer;

namespace ProgVorazCs.Core;

/// <summary>Minimum-piece dynamic programming, matching the native monotone-queue solver.</summary>
internal static class DynamicChangeEngine
{
    private const int MaxChoices = 32_000_000;
    private const int Infinity = int.MaxValue / 4;

    internal static Answer? Minimum(int target, int[] values, IReadOnlyList<BigInteger>? stock,
        bool nearest, int? maxCoins = null)
    {
        int stride = target + 1;
        if (stock is not null && values.Length > MaxChoices / stride)
            return SparseMinimum(target, values, stock, nearest, maxCoins);

        int[] best = Enumerable.Repeat(Infinity, stride).ToArray();
        best[0] = 0;
        int[] coin = stock is null ? new int[stride] : [];
        int[] choice = stock is not null ? new int[values.Length * stride] : [];

        if (stock is null)
        {
            for (int sum = 1; sum <= target; ++sum)
            {
                coin[sum] = -1;
                for (int i = 0; i < values.Length; ++i)
                {
                    int value = values[i];
                    if (value <= sum && best[sum - value] != Infinity &&
                        best[sum - value] + 1 < best[sum])
                    {
                        best[sum] = best[sum - value] + 1;
                        coin[sum] = i;
                    }
                }
            }
        }
        else
        {
            int[] next = new int[stride], queue = new int[stride], scores = new int[stride];
            for (int i = 0; i < values.Length; ++i)
            {
                int value = values[i];
                if (value > target)
                    continue;
                int limit = (int)BigInteger.Min(stock[i], target / value);
                if (limit == 0)
                    continue;

                // Minimize best[residue + k*value] + m-k over m-limit <= k <= m.
                // Each predecessor enters and leaves the monotone queue once.
                for (int residue = 0; residue < value; ++residue)
                {
                    int head = 0, tail = 0, m = 0;
                    for (int sum = residue; sum <= target; sum += value, ++m)
                    {
                        if (best[sum] != Infinity)
                        {
                            int score = best[sum] - m;
                            while (tail > head && scores[tail - 1] >= score)
                                --tail;
                            queue[tail] = m;
                            scores[tail++] = score;
                        }
                        while (tail > head && m - queue[head] > limit)
                            ++head;
                        next[sum] = Infinity;
                        if (tail > head)
                        {
                            next[sum] = scores[head] + m;
                            choice[i * stride + sum] = m - queue[head];
                        }
                    }
                }
                (best, next) = (next, best);
            }
        }

        int covered = target, maximum = maxCoins ?? target;
        if (nearest)
            while (covered > 0 && (best[covered] == Infinity || best[covered] > maximum))
                --covered;
        if (best[covered] == Infinity || best[covered] > maximum || nearest && covered == 0)
            return null;

        BigInteger[] counts = new BigInteger[values.Length];
        int remaining = covered;
        if (stock is not null)
        {
            for (int i = values.Length - 1; i >= 0; --i)
            {
                int used = choice[i * stride + remaining];
                counts[i] = used;
                remaining -= used * values[i];
            }
        }
        else
        {
            while (remaining > 0)
            {
                int i = coin[remaining];
                counts[i]++;
                remaining -= values[i];
            }
        }
        return new Answer(covered, counts);
    }

    private sealed record Node(Node? Previous, int Denomination, int Quantity);

    // Preserve the original sparse binary-grouping fallback when dense choice storage
    // would exceed the allocation budget.
    private static Answer? SparseMinimum(int target, int[] values, IReadOnlyList<BigInteger> stock,
        bool nearest, int? maxCoins = null)
    {
        const int inf = int.MaxValue / 4;
        int[] minimum = Enumerable.Repeat(inf, target + 1).ToArray();
        Node?[] plans = new Node?[target + 1];
        minimum[0] = 0;
        for (int i = 0; i < values.Length; i++)
        {
            int v = values[i];
            if (v > target) continue;
            int units = (int)BigInteger.Min(stock[i], target / v);
            // Descomposicion binaria acotada: O(log(stock)*amount).
            for (int chunk = 1; units > 0; chunk = chunk > units / 2 ? units : chunk * 2)
            {
                int take = Math.Min(units, chunk);
                units -= take;
                int cost = take * v;
                for (int s = target; s >= cost; --s)
                    if (minimum[s - cost] != inf && minimum[s - cost] + take < minimum[s])
                    {
                        minimum[s] = minimum[s - cost] + take;
                        plans[s] = new Node(plans[s - cost], i, take);
                    }
            }
        }
        int covered = target;
        if (nearest)
            while (covered > 0 && (minimum[covered] == inf ||
                maxCoins.HasValue && minimum[covered] > maxCoins.Value)) --covered;
        if (minimum[covered] == inf || nearest && covered == 0 ||
            maxCoins.HasValue && minimum[covered] > maxCoins.Value) return null;
        return new Answer(covered, Extract(plans[covered], values.Length));
    }

    private static BigInteger[] Extract(Node? plan, int size)
    {
        var result = new BigInteger[size];
        for (var node = plan; node is not null; node = node.Previous)
            result[node.Denomination] += node.Quantity;
        return result;
    }
}
