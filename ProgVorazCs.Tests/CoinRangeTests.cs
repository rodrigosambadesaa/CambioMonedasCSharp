using ProgVorazCs.Core;

internal static class CoinRangeTests
{
    public static void Run()
    {
        static void Check(string? text, bool empty, bool space, bool valid, int min, int? max)
        {
            if (CoinRange.TryParse(text, empty, space, out int a, out int? b) != valid ||
                (valid ? a != min || b != max : a != 0 || b is not null))
                throw new Exception($"Unexpected range: {text} => {a}, {b}");
        }

        foreach (string invalid in new[] { "=", "-", "1-", "-1", "+1", "1--2", "=1-2",
            "3-2", "1=2", "==2", "1x", "1.2", "１２", "1 2", "1\0" + "2" })
            Check(invalid, false, false, false, 0, null);

        Check(null, true, true, false, 0, null);
        Check("", true, false, true, 0, null);
        Check("", false, false, false, 0, null);
        Check(" \t", true, true, true, 0, null);
        Check(" \t", false, true, false, 0, null);
        Check("0", false, false, true, 0, 0);
        Check("=0", false, false, true, 0, 0);
        Check("0-0", false, false, true, 0, 0);
        Check("0-03", false, false, true, 0, 3);
        Check(" = 00012 ", false, true, true, 12, 12);
        Check(" 1 - 12 ", false, true, true, 1, 12);
        Check(" 1 - 12 ", false, false, false, 0, null);
        Check("2147483647", false, false, true, 0, int.MaxValue);
        Check("2147483648", false, false, false, 0, null);
        Check(new string('9', 50), false, false, false, 0, null);
        Check(new string('0', 512), false, false, true, 0, 0);
        Check(new string('0', 512) + "x", false, false, false, 0, null);
        for (int lo = 0; lo <= 99; ++lo)
            for (int hi = 0; hi <= 99; ++hi)
                Check($"{lo}-{hi}", false, false, lo <= hi, lo, hi);

        Console.WriteLine("PASS coin range: 10000 ordered pairs and boundary checks");
    }
}
