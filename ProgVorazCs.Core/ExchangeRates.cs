using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace ProgVorazCs.Core;

/// <summary>
/// Tipos de cambio deterministas (rates_stub.json) y fuente HTTP opcional.
/// No se interpreta contenido JSON mediante búsqueda de substrings.
/// </summary>
public static class ExchangeRates
{
    private const int MaxProviderBytes = 16 * 1024;

    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false
    })
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private static readonly IReadOnlyDictionary<string, string> Codes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["euro"] = "EUR", ["dolar"] = "USD", ["yen"] = "JPY",
            ["libra"] = "GBP", ["franco_suizo"] = "CHF",
            ["dolar_canadiense"] = "CAD", ["dolar_australiano"] = "AUD",
            ["yuan_chino"] = "CNY", ["peso_mexicano"] = "MXN"
        };

    public static string IsoCode(string name)
    {
        string normalized = PortableServices.MapCurrency(name);
        if (Codes.TryGetValue(normalized, out string? iso))
            return iso;
        if (normalized.Length == 3 && normalized.All(c => c is >= 'a' and <= 'z'))
            return normalized.ToUpperInvariant();
        throw new ArgumentException("Moneda sin codigo ISO reconocido: " + name);
    }

    public static async Task<decimal> GetRateAsync(string from, string to, string root,
        CancellationToken cancellationToken = default)
    {
        return (await GetExactRateAsync(from, to, root, cancellationToken)).ToDecimal();
    }

    public static async Task<ExactExchangeRate> GetExactRateAsync(string from, string to, string root,
        CancellationToken cancellationToken = default)
    {
        string sourceIso = IsoCode(from);
        string destinationIso = IsoCode(to);
        if (sourceIso == destinationIso) return ExactExchangeRate.Parse("1");

        // Modo stub: reproducible, sin red, utilizado en CI.
        if (string.Equals(Environment.GetEnvironmentVariable("PROGVORAZ_EXCHANGE_SOURCE"),
            "stub", StringComparison.OrdinalIgnoreCase))
            return LoadExactStub(sourceIso, destinationIso, root);

        // Replica el proveedor opcional del original en C. Si la API exige una
        // clave o devuelve error, se usa la configuración local sin inventar tasas.
        try
        {
            // Frankfurter v2 publishes reference rates without requiring an API key.
            // These are published reference rates, not real-time market quotes.
            string endpoint = "https://api.frankfurter.dev/v2/rate/"
                + sourceIso.ToLowerInvariant() + "/" + destinationIso.ToLowerInvariant();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            CancellationToken requestToken = deadline.Token;
            using HttpResponseMessage response = await Client.GetAsync(endpoint,
                HttpCompletionOption.ResponseHeadersRead, requestToken);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxProviderBytes)
                throw new InvalidDataException("Respuesta de tasas excesivamente grande.");
            await using Stream stream = await response.Content.ReadAsStreamAsync(requestToken);
            byte[] buffer = new byte[MaxProviderBytes + 1];
            int used = 0;
            while (used < buffer.Length)
            {
                int count = await stream.ReadAsync(buffer.AsMemory(used), requestToken);
                if (count == 0) break;
                used += count;
            }
            if (used > MaxProviderBytes)
                throw new InvalidDataException("Respuesta de tasas excesivamente grande.");
            return ParseExactReferenceRate(buffer.AsMemory(0, used), sourceIso, destinationIso);
        }
        catch (Exception exception) when (exception is HttpRequestException or
            OperationCanceledException or JsonException or IOException or InvalidDataException or OverflowException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
        }
        return LoadExactStub(sourceIso, destinationIso, root);
    }

    /// <summary>Validate a bounded provider response without performing network I/O.</summary>
    public static decimal ParseReferenceRate(ReadOnlyMemory<byte> payload, string sourceIso,
        string destinationIso)
    {
        return ParseExactReferenceRate(payload, sourceIso, destinationIso).ToDecimal();
    }

    private static bool IsIso(string code) =>
        code is not null && code.Length == 3 && code.All(c => c is >= 'A' and <= 'Z');

    // Match the native flat-object wire format. Plain ASCII keys, strings
    // and numeric values only; nested structures and escaped keys are not
    // supported by any of the three deterministic rate readers.
    private static JsonDocument ParseFlatRates(ReadOnlyMemory<byte> payload)
    {
        if (payload.IsEmpty || payload.Length > MaxProviderBytes)
            throw new InvalidDataException("Longitud de documento de tasas invalida.");
        foreach (byte value in payload.Span)
            if (value >= 127 || value == (byte)'\\')
                throw new InvalidDataException("Formato de tasas no admitido.");

        JsonDocument document = JsonDocument.Parse(payload);
        try
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Formato de tasas incorrecto.");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new InvalidDataException("Campo duplicado: " + property.Name);
                if (property.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
                    throw new InvalidDataException("Valor de tasa no admitido.");
            }
            return document;
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    public static ExactExchangeRate ParseExactReferenceRate(ReadOnlyMemory<byte> payload,
        string sourceIso, string destinationIso)
    {
        if (!IsIso(sourceIso) || !IsIso(destinationIso))
            throw new InvalidDataException("Codigo ISO invalido.");
        using JsonDocument document = ParseFlatRates(payload);
        JsonElement root = document.RootElement;
        if (!root.TryGetProperty("base", out JsonElement baseCode)
            || baseCode.ValueKind != JsonValueKind.String
            || !string.Equals(baseCode.GetString(), sourceIso, StringComparison.Ordinal)
            || !root.TryGetProperty("quote", out JsonElement quoteCode)
            || quoteCode.ValueKind != JsonValueKind.String
            || !string.Equals(quoteCode.GetString(), destinationIso, StringComparison.Ordinal)
            || !root.TryGetProperty("rate", out JsonElement rate)
            || rate.ValueKind != JsonValueKind.Number
             )
            throw new InvalidDataException("Respuesta de tasas invalida.");
        return ExactExchangeRate.Parse(rate.GetRawText(), allowExponent: true);
    }

    public static decimal LoadStub(string fromIso, string toIso, string root)
    {
        return LoadExactStub(fromIso, toIso, root).ToDecimal();
    }

    public static ExactExchangeRate LoadExactStub(string fromIso, string toIso, string root)
    {
        if (!IsIso(fromIso) || !IsIso(toIso))
            throw new InvalidDataException("Codigo ISO invalido.");
        if (fromIso == toIso)
            return ExactExchangeRate.Parse("1");

        string path = Path.Combine(root, "rates_stub.json");
        if (!File.Exists(path))
            throw new InvalidDataException("No existe una tasa disponible: " + fromIso + "_" + toIso);

        // Bound raw bytes before parsing, including files with a multibyte
        // encoding. Do not silently strip a BOM or decode alternate encodings.
        using FileStream stream = File.OpenRead(path);
        byte[] buffer = new byte[MaxProviderBytes + 1];
        int length = 0;
        while (length < buffer.Length)
        {
            int read = stream.Read(buffer, length, buffer.Length - length);
            if (read == 0) break;
            length += read;
        }
        using JsonDocument document = ParseFlatRates(buffer.AsMemory(0, length));
        if (!document.RootElement.TryGetProperty(fromIso + "_" + toIso, out JsonElement rate)
            || rate.ValueKind != JsonValueKind.Number)
            throw new InvalidDataException("Tasa ausente o invalida: " + fromIso + "_" + toIso);
        return ExactExchangeRate.Parse(rate.GetRawText());
    }

    /// <summary>
    /// Multiplicación y redondeo de BigInteger mediante la escala decimal exacta.
    /// Equivale a floor(amount * rate + 0.5) para cantidades no negativas.
    /// </summary>
    public static BigInteger ConvertCents(BigInteger amount, decimal rate)
    {
        if (amount < 0 || rate <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        return BigIntArithmetic.MultiplyDecimalHalfUp(amount, rate);
    }
}
