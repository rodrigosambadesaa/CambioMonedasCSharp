namespace ProgVorazCs.Core;

/// <summary>CSV output with quoting for embedded separators, quotes and line breaks.</summary>
public static class CsvIo
{
    public static void WriteHeader(TextWriter output, bool english)
    {
        WriteRow(output, english
            ? new[] { "mode", "currency", "amount", "result", "note" }
            : new[] { "modo", "moneda", "monto", "resultado", "nota" });
    }

    public static string Escape(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static void WriteRow(TextWriter output, params string[] values)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(values);
        // Validate the entire record before emitting any bytes. A null
        // field late in the row must not leave a partial CSV record.
        foreach (string value in values)
        {
            ArgumentNullException.ThrowIfNull(value);
        }

        for (int i = 0; i < values.Length; i++)
        {
            if (i != 0)
            {
                output.Write(',');
            }
            output.Write(Escape(values[i]));
        }

        output.WriteLine();
    }
}
