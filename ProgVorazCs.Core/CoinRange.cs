namespace ProgVorazCs.Core;

/// <summary>Shared coin count syntax for interactive and CSV input.</summary>
public static class CoinRange
{
    public static bool TryParse(string? text, bool allowEmpty, bool ignoreSpace,
        out int minimum, out int? maximum)
    {
        minimum = 0;
        maximum = null;
        if (text is null)
            return false;

        int first = 0, value = 0;
        bool digits = false, exact = false, range = false;
        foreach (char c in text)
        {
            if (ignoreSpace && c is ' ' or '\t' or '\r' or '\n' or '\v' or '\f')
                continue;
            if (c == '=' && !digits && !exact && !range)
            {
                exact = true;
                continue;
            }
            if (c == '-' && digits && !exact && !range)
            {
                first = value;
                value = 0;
                digits = false;
                range = true;
                continue;
            }
            if (c < '0' || c > '9')
                return false;
            int digit = c - '0';
            if (value > (int.MaxValue - digit) / 10)
                return false;
            value = value * 10 + digit;
            digits = true;
        }

        if (!digits)
            return allowEmpty && !exact && !range;
        if (range && first > value)
            return false;
        minimum = exact ? value : first;
        maximum = value;
        return true;
    }
}
