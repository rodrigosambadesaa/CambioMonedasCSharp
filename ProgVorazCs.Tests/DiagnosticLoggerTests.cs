using ProgVorazCs.Core;

internal static class DiagnosticLoggerTests
{
    private static void Check(bool condition, string reason)
    {
        if (!condition)
        {
            throw new Exception(reason);
        }
    }

    private sealed class FailingFlushWriter : StringWriter
    {
        public override void Flush() => throw new IOException("Simulated write failure.");
    }

    public static void Run()
    {
        using var log = new StringWriter();
        DiagnosticLogger.Write(log, "INFO: first\r\nforged\0\tend");
        DiagnosticLogger.Write(log, "ERROR: value=42; plain");
        DiagnosticLogger.Write(log, "INFO: ");
        string[] expected = ["INFO: first\\r\\nforged??end", "ERROR: value=42; plain", "INFO: "];
        Check(log.ToString() == string.Join(Environment.NewLine, expected) + Environment.NewLine,
            "diagnostic injection prevention");

        Check(DiagnosticLogger.Sanitize("ordinary") == "ordinary", "ordinary log text");
        Check(DiagnosticLogger.Sanitize("\u007f") == "?", "ASCII DEL");
        Check(DiagnosticLogger.Sanitize("euro: é") == "euro: é", "printable Unicode");
        DiagnosticLogger.Write(null, "disabled");

        using var failing = new FailingFlushWriter();
        bool rejected = false;
        try
        {
            DiagnosticLogger.Write(failing, "must report flush failure");
        }
        catch (IOException)
        {
            rejected = true;
        }
        Check(rejected, "diagnostic writer propagates flush failure");
    }
}
