using System.Globalization;
using System.Numerics;

namespace ProgVorazCs.Core;

/// <summary>
/// Nonnegative arbitrary-precision arithmetic contract corresponding to bigint.c.
/// Uses the native .NET BigInteger representation rather than duplicating its
/// implementation or introducing manual memory ownership.
/// </summary>
public static class BigIntArithmetic
{
    /// <summary>Parse only nonempty ASCII decimal digits; normalize leading zeros.</summary>
    public static bool TryParseNonnegative(string? text, out BigInteger value)
    {
        value = BigInteger.Zero;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        foreach (char digit in text)
        {
            if (digit < '0' || digit > '9')
            {
                return false;
            }
        }

        return BigInteger.TryParse(text, NumberStyles.None,
            CultureInfo.InvariantCulture, out value);
    }

    private static void RequireNonnegative(BigInteger value, string parameter)
    {
        if (value.Sign < 0)
        {
            throw new ArgumentOutOfRangeException(parameter);
        }
    }

    public static BigInteger Add(BigInteger left, BigInteger right)
    {
        RequireNonnegative(left, nameof(left));
        RequireNonnegative(right, nameof(right));
        return left + right;
    }

    public static BigInteger Subtract(BigInteger left, BigInteger right)
    {
        RequireNonnegative(left, nameof(left));
        RequireNonnegative(right, nameof(right));
        if (left < right)
        {
            throw new ArgumentOutOfRangeException(nameof(right));
        }
        return left - right;
    }

    public static BigInteger Multiply(BigInteger left, BigInteger right)
    {
        RequireNonnegative(left, nameof(left));
        RequireNonnegative(right, nameof(right));
        return left * right;
    }

    /// <summary>
    /// Return distinct quotient and remainder values. For valid inputs,
    /// dividend = divisor * quotient + remainder and 0 <= remainder < divisor.
    /// </summary>
    public static (BigInteger Quotient, BigInteger Remainder) Divide(
        BigInteger dividend, BigInteger divisor)
    {
        RequireNonnegative(dividend, nameof(dividend));
        RequireNonnegative(divisor, nameof(divisor));
        if (divisor.IsZero)
        {
            throw new DivideByZeroException();
        }

        BigInteger quotient = BigInteger.DivRem(dividend, divisor, out BigInteger remainder);
        return (quotient, remainder);
    }

    /// <summary>Sum a nonempty vector of nonnegative quantities exactly.</summary>
    public static BigInteger PieceCount(IReadOnlyList<BigInteger> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        if (counts.Count == 0)
            throw new ArgumentException("Count vector is empty.", nameof(counts));
        BigInteger total = BigInteger.Zero;
        foreach (BigInteger count in counts)
        {
            RequireNonnegative(count, nameof(counts));
            total += count;
        }
        return total;
    }

    /// <summary>
    /// Calculate the exact monetary value of a denomination/count vector.
    /// Both lists must describe the same nonempty set of denominations,
    /// each denomination must be positive, and counts must be nonnegative.
    /// Uses arbitrary precision throughout; no conversion to machine integers.
    /// </summary>
    public static BigInteger MonetaryValue(IReadOnlyList<BigInteger> denominations,
        IReadOnlyList<BigInteger> counts)
    {
        ArgumentNullException.ThrowIfNull(denominations);
        ArgumentNullException.ThrowIfNull(counts);
        if (denominations.Count == 0 || denominations.Count != counts.Count)
        {
            throw new ArgumentException("Denomination and count lengths differ or are empty.");
        }

        BigInteger total = BigInteger.Zero;
        for (int i = 0; i < denominations.Count; i++)
        {
            BigInteger denomination = denominations[i];
            BigInteger count = counts[i];
            if (denomination.Sign <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(denominations),
                    "Denominations must be positive.");
            }
            RequireNonnegative(count, nameof(counts));
            total += denomination * count;
        }

        return total;
    }

    /// <summary>
    /// Scale a nonnegative monetary amount by an exact positive decimal rate.
    /// Round halfway cases upward using integer arithmetic only.
    /// </summary>
    public static BigInteger MultiplyDecimalHalfUp(BigInteger amount, decimal rate)
    {
        RequireNonnegative(amount, nameof(amount));
        if (rate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rate));
        }

        int[] bits = decimal.GetBits(rate);
        BigInteger significand = ((BigInteger)(uint)bits[2] << 64)
            | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        int scale = (bits[3] >> 16) & 0xff;
        BigInteger divisor = BigInteger.Pow(10, scale);
        var (quotient, remainder) = Divide(Multiply(amount, significand), divisor);
        return remainder * 2 >= divisor ? quotient + 1 : quotient;
    }
}
