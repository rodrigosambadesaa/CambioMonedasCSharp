using System.Globalization;
using System.Numerics;

namespace ProgVorazCs.Core;

/// <summary>
/// A positive decimal rate represented exactly as a rational number.
/// The native C reference permits up to 120 decimal digits, with a bounded
/// exponent and scale. No conversion through binary floating point or decimal
/// occurs on the exact monetary path.
/// </summary>
public sealed class ExactExchangeRate
{
    public string Text { get; }
    public BigInteger Numerator { get; }
    public BigInteger Denominator { get; }

    private ExactExchangeRate(string text, BigInteger numerator, BigInteger denominator)
    {
        Text = text;
        Numerator = numerator;
        Denominator = denominator;
    }

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    public static ExactExchangeRate Parse(string text, bool allowExponent = false)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 128)
            throw new InvalidDataException("Tasa invalida o demasiado precisa.");

        int position = 0;
        var digits = new System.Text.StringBuilder(120);
        while (position < text.Length && IsDigit(text[position]))
            digits.Append(text[position++]);

        if (digits.Length == 0 || (digits.Length > 1 && digits[0] == '0'))
            throw new InvalidDataException("Tasa invalida.");

        int fractional = 0;
        if (position < text.Length && text[position] == '.')
        {
            position++;
            while (position < text.Length && IsDigit(text[position]))
            {
                digits.Append(text[position++]);
                fractional++;
            }
            if (fractional == 0)
                throw new InvalidDataException("Tasa invalida.");
        }

        int exponent = 0;
        if (allowExponent && position < text.Length && text[position] is 'e' or 'E')
        {
            position++;
            int start = position;
            if (position < text.Length && text[position] is '+' or '-')
                position++;
            int exponentDigits = position;
            while (position < text.Length && IsDigit(text[position]))
                position++;
            if (position == exponentDigits ||
                !int.TryParse(text.AsSpan(start, position - start),
                    NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent)
                || exponent is < -200 or > 200)
                throw new InvalidDataException("Exponente de tasa invalido.");
        }

        int scale = fractional - exponent;
        if (position != text.Length || digits.Length > 120 || scale is < -200 or > 200
            || (!allowExponent && text.Length > 120))
            throw new InvalidDataException("Tasa invalida o demasiado precisa.");

        BigInteger numerator = BigInteger.Parse(digits.ToString(), CultureInfo.InvariantCulture);
        if (numerator.IsZero)
            throw new InvalidDataException("Tasa cero.");

        if (scale < 0)
        {
            numerator *= BigInteger.Pow(10, -scale);
            scale = 0;
        }
        BigInteger denominator = BigInteger.Pow(10, scale);
        return new ExactExchangeRate(text, numerator, denominator);
    }

    public BigInteger ConvertCents(BigInteger amount)
    {
        if (amount.Sign < 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        BigInteger quotient = BigInteger.DivRem(amount * Numerator, Denominator,
            out BigInteger remainder);
        return remainder * 2 >= Denominator ? quotient + 1 : quotient;
    }

    // Compatibility for callers of the historical decimal-valued API.
    // Monetary operations use ConvertCents directly instead.
    public decimal ToDecimal()
    {
        decimal value = decimal.Parse(Text, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (value <= 0m)
            throw new InvalidDataException("Tasa demasiado pequena para System.Decimal.");
        return value;
    }

    public override string ToString() => Text;
}
