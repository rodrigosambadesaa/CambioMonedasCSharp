using System.Text;

namespace ProgVorazCs.Core;

/// <summary>Strict raw-byte HTTP framing, equivalent to http_request_parser.h.</summary>
internal static class HttpRequestParser
{
    internal readonly record struct Header(string Method, string Path, int ContentLength);

    private static bool IsToken(byte value) =>
        value is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z'
            or >= (byte)'0' and <= (byte)'9'
        || "!#$%&'*+-.^`|~"u8.Contains(value);

    private static bool TryReadLine(ref ReadOnlySpan<byte> source, out ReadOnlySpan<byte> line)
    {
        int end = source.IndexOf((byte)'\r');
        if (end < 0 || end + 1 >= source.Length || source[end + 1] != (byte)'\n')
        {
            line = default;
            return false;
        }
        line = source[..end];
        if (line.Contains((byte)'\n') || line.Contains((byte)0))
        {
            return false;
        }
        source = source[(end + 2)..];
        return true;
    }

    private static bool IsField(ReadOnlySpan<byte> field, ReadOnlySpan<byte> lower)
    {
        if (field.Length != lower.Length)
        {
            return false;
        }
        for (int i = 0; i < field.Length; ++i)
        {
            byte value = field[i];
            if (value is >= (byte)'A' and <= (byte)'Z')
            {
                value = (byte)(value + 32);
            }
            if (value != lower[i])
            {
                return false;
            }
        }
        return true;
    }

    private static bool TryRequestLine(ReadOnlySpan<byte> line, out string method, out string path)
    {
        method = path = "";
        int first = line.IndexOf((byte)' ');
        if (first is < 1 or >= 32)
        {
            return false;
        }
        foreach (byte value in line[..first])
        {
            if (!IsToken(value))
            {
                return false;
            }
        }

        ReadOnlySpan<byte> targetAndVersion = line[(first + 1)..];
        int second = targetAndVersion.IndexOf((byte)' ');
        if (second is < 1 or >= 512 || targetAndVersion[0] != (byte)'/')
        {
            return false;
        }
        ReadOnlySpan<byte> target = targetAndVersion[..second];
        foreach (byte value in target)
        {
            if (value is <= 32 or >= 127)
            {
                return false;
            }
        }

        ReadOnlySpan<byte> version = targetAndVersion[(second + 1)..];
        if (!version.SequenceEqual("HTTP/1.1"u8) && !version.SequenceEqual("HTTP/1.0"u8))
        {
            return false;
        }
        method = Encoding.ASCII.GetString(line[..first]);
        path = Encoding.ASCII.GetString(target);
        return true;
    }

    // Parse all fields before returning a size error; duplicate or malformed
    // lengths take precedence over an otherwise valid excessive length.
    internal static int Parse(ReadOnlySpan<byte> source, int maxBody, out Header header)
    {
        header = default;
        if (!TryReadLine(ref source, out var firstLine) ||
            !TryRequestLine(firstLine, out string method, out string path))
        {
            return 400;
        }

        bool hasLength = false;
        int length = 0;
        while (true)
        {
            if (!TryReadLine(ref source, out var line))
            {
                return 400;
            }
            if (line.IsEmpty)
            {
                if (!source.IsEmpty)
                {
                    return 400;
                }
                break;
            }

            int colon = line.IndexOf((byte)':');
            if (colon <= 0)
            {
                return 400;
            }
            ReadOnlySpan<byte> name = line[..colon];
            foreach (byte value in name)
            {
                if (!IsToken(value))
                {
                    return 400;
                }
            }
            ReadOnlySpan<byte> field = line[(colon + 1)..];
            foreach (byte value in field)
            {
                if ((value < 32 && value != (byte)'\t') || value == 127)
                {
                    return 400;
                }
            }
            if (IsField(name, "transfer-encoding"u8))
            {
                return 400;
            }
            if (!IsField(name, "content-length"u8))
            {
                continue;
            }
            if (hasLength)
            {
                return 400;
            }
            hasLength = true;
            while (!field.IsEmpty && field[0] is (byte)' ' or (byte)'\t')
            {
                field = field[1..];
            }
            while (!field.IsEmpty && field[^1] is (byte)' ' or (byte)'\t')
            {
                field = field[..^1];
            }
            if (field.IsEmpty)
            {
                return 400;
            }
            foreach (byte digit in field)
            {
                if (digit is < (byte)'0' or > (byte)'9')
                {
                    return 400;
                }
                int value = digit - (byte)'0';
                // Saturate, never overflow. Exact marginal oversizes remain
                // available for the bounded TCP drain after rejection.
                length = length > (int.MaxValue - value) / 10
                    ? int.MaxValue : length * 10 + value;
            }
        }

        header = new Header(method, path, length);
        if (length > maxBody)
        {
            return 413;
        }
        return !hasLength && method == "POST" && path == "/batch" ? 411 : 0;
    }
}
