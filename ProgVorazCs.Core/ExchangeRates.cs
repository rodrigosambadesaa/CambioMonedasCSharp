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

    public static ExactExchangeRate ParseExactReferenceRate(ReadOnlyMemory<byte> payload,
        string sourceIso, string destinationIso)
    {
        if (payload.Length > MaxProviderBytes)
            throw new InvalidDataException("Respuesta de tasas excesivamente grande.");
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Formato de respuesta incorrecto.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (!seen.Add(property.Name))
                throw new InvalidDataException("Campo duplicado: " + property.Name);
        }
        if (!root.TryGetProperty("base", out JsonElement baseCode)
            || baseCode.ValueKind != JsonValueKind.String
            || !string.Equals(baseCode.GetString(), sourceIso, StringComparison.OrdinalIgnoreCase)
            || !root.TryGetProperty("quote", out JsonElement quoteCode)
            || quoteCode.ValueKind != JsonValueKind.String
            || !string.Equals(quoteCode.GetString(), destinationIso, StringComparison.OrdinalIgnoreCase)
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
        string path = Path.Combine(root, "rates_stub.json");
        if (!File.Exists(path))
            throw new InvalidDataException("No existe una tasa disponible: " + fromIso + "_" + toIso);

        // Read at most 16 Ki UTF-16 chars: a corrupt or hostile fixture must
        // never be able to make the process allocate an unbounded JSON buffer.
        const int maxStubChars = 16 * 1024;
        using StreamReader reader = new(path, new System.Text.UTF8Encoding(false, true));
        char[] buffer = new char[maxStubChars + 1];
        int length = reader.ReadBlock(buffer, 0, buffer.Length);
        if (length > maxStubChars)
            throw new InvalidDataException("Archivo de tasas excesivamente grande.");
        using JsonDocument document = JsonDocument.Parse(new string(buffer, 0, length));
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Formato de tasas incorrecto.");
        // JsonElement.TryGetProperty returns the LAST matching key. Reject
        // duplicate keys explicitly to match the strict native implementations.
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
            if (!names.Add(property.Name))
                throw new InvalidDataException("Tasa duplicada: " + property.Name);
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
        int[] bits = decimal.GetBits(rate);
        BigInteger significand = ((BigInteger)(uint)bits[2] << 64)
            | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        int scale = (bits[3] >> 16) & 0xff;
        BigInteger divisor = BigInteger.Pow(10, scale);
        return (amount * significand * 2 + divisor) / (divisor * 2);
    }
}
