using System.Text;

namespace ProgVorazCs.Core;

/// <summary>Scoped diagnostic logging for CLI and service operations.</summary>
public static class DiagnosticLogger
{
    /// <summary>
    /// Escape line breaks and control characters so untrusted CSV data cannot
    /// forge additional log entries. Preserve printable Unicode.
    /// </summary>
    public static string Sanitize(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var result = new StringBuilder(message.Length);
        foreach (char character in message)
        {
            switch (character)
            {
                case '\r':
                    result.Append("\\r");
                    break;
                case '\n':
                    result.Append("\\n");
                    break;
                default:
                    result.Append(char.IsControl(character) || character is '\u2028' or '\u2029'
                        ? '?' : character);
                    break;
            }
        }

        return result.ToString();
    }

    // The writer is owned by the caller. Flush diagnostics as they occur;
    // a write/flush failure remains visible instead of being silently ignored.
    public static void Write(TextWriter? writer, string message)
    {
        if (writer is null)
        {
            return;
        }

        writer.WriteLine(Sanitize(message));
        writer.Flush();
    }
}
