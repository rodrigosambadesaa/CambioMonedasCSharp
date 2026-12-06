using ProgVorazCs.Core;

internal static class CsvIoTests
{
    private static void Check(bool condition, string reason)
    {
        if (!condition)
            throw new Exception(reason);
    }

    public static void Run()
    {
        // Standalone CSV: preserve quoting and line boundaries.
        Check(CsvIo.Escape("") == "", "CSV empty field");
        Check(CsvIo.Escape("€") == "€", "CSV Unicode field");
        Check(CsvIo.Escape("a\0,b") == "\"a\0,b\"", "CSV length-delimited NUL");
        Check(CsvIo.Escape("\",\"") == "\"\"\",\"\"\"", "CSV multiple quotes");
        using (var exactRow = new StringWriter { NewLine = "\n" })
        {
            CsvIo.WriteRow(exactRow, "plain", "a,b", "a\"b", "a\rb", "a\nb", "");
            CsvIo.WriteRow(exactRow);
            Check(exactRow.ToString() == "plain,\"a,b\",\"a\"\"b\",\"a\rb\",\"a\nb\",\n\n",
                "CSV exact row and empty row");
        }
        Check(CsvIo.Escape("ordinary") == "ordinary", "CSV plain field");
        Check(CsvIo.Escape("a,b") == "\"a,b\"", "CSV comma");
        Check(CsvIo.Escape("a\"b") == "\"a\"\"b\"", "CSV quote");
        Check(CsvIo.Escape("a\rb") == "\"a\rb\"", "CSV carriage return");
        Check(CsvIo.Escape("a\nb") == "\"a\nb\"", "CSV line feed");
        using (var csvOutput = new StringWriter())
        {
            CsvIo.WriteHeader(csvOutput, true);
            CsvIo.WriteRow(csvOutput, "a", "euro", "6", "OK", "a,b");
            Check(csvOutput.ToString().Contains("mode,currency,amount,result,note"), "CSV header");
            Check(csvOutput.ToString().Contains("a,euro,6,OK,\"a,b\""), "CSV row");
        }
        // A malformed late field must not leave a partial row in the output.
        using (var invalidCsv = new StringWriter())
        {
            bool rejected = false;
            try
            {
                CsvIo.WriteRow(invalidCsv, "valid", null!);
            }
            catch (ArgumentNullException)
            {
                rejected = true;
            }
            Check(rejected && invalidCsv.ToString().Length == 0,
                "CSV rejects null field before writing");
        }
        using (var closedCsv = new StringWriter())
        {
            closedCsv.Close();
            bool rejected = false;
            try
            {
                CsvIo.WriteRow(closedCsv, "valid");
            }
            catch (ObjectDisposedException)
            {
                rejected = true;
            }
            Check(rejected, "CSV propagates writer failure");
        }
        Console.WriteLine("CsvIoTests contract passed.");
    }
}
