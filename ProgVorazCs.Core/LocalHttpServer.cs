using System.Net;
using System.Text;

namespace ProgVorazCs.Core;

/// <summary>
/// Implementacion HTTP de los tres endpoints del servidor C.
/// Solo loopback, sin acceso externo, sin ficheros temporales compartidos.
/// </summary>
public static class LocalHttpServer
{
    private const int MaxRequestBytes = 1024 * 1024;
    private const int MaxConcurrentRequests = 32;

    public static async Task ServeAsync(PortableServices services, int port, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        using HttpListener listener = new();
        listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
        listener.Start();
        var handlers = new HashSet<Task>();
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                HttpListenerContext context;
                try { context = await listener.GetContextAsync().WaitAsync(cancel); }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested) { break; }

                // Reap completed handlers and cap concurrent clients. A stalled
                // request body must never monopolize the accept loop or starve
                // independent health checks and short requests.
                foreach (Task completed in handlers.Where(task => task.IsCompleted).ToArray())
                {
                    handlers.Remove(completed);
                    await completed;
                }
                if (handlers.Count >= MaxConcurrentRequests)
                {
                    Task completed = await Task.WhenAny(handlers);
                    handlers.Remove(completed);
                    await completed;
                }
                handlers.Add(HandleSafelyAsync(services, context, cancel));
            }
        }
        finally
        {
            listener.Stop();
            await Task.WhenAll(handlers);
        }
    }

    private static async Task HandleSafelyAsync(PortableServices services,
        HttpListenerContext context, CancellationToken cancel)
    {
        try { await HandleAsync(services, context, cancel); }
        catch (Exception error)
        {
            // Diagnostics do not include untrusted request contents.
            if (!cancel.IsCancellationRequested)
                Console.Error.WriteLine("HTTP handler: " + error.GetType().Name);
            // One malformed or abruptly disconnected client must not terminate
            // the listener or leave an unobserved request-handler exception.
            try { context.Response.Abort(); }
            catch (HttpListenerException) { }
            catch (ObjectDisposedException) { }
        }
    }

    // HttpListener parses the request before dispatch. Validate the framing
    // information it exposes; malformed raw fields may already have been
    // rejected by the platform and are not accessible to this layer.
    private static int ValidateFraming(HttpListenerRequest request)
    {
        if (request.Headers.GetValues("Transfer-Encoding") is { Length: > 0 })
            return 400;

        string[]? lengths = request.Headers.GetValues("Content-Length");
        if (lengths is not null)
        {
            if (lengths.Length != 1)
                return 400;
            string text = lengths[0].Trim(' ', '\t');
            if (text.Length == 0)
                return 400;
            long parsed = 0;
            bool excessive = false;
            foreach (char digit in text)
            {
                if (digit is < '0' or > '9')
                    return 400;
                int value = digit - '0';
                if (parsed > (MaxRequestBytes - value) / 10)
                    excessive = true;
                if (!excessive)
                    parsed = parsed * 10 + value;
            }
            if (excessive)
                return 413;
            if (parsed != request.ContentLength64)
                return 400;
        }

        if (request.ContentLength64 > MaxRequestBytes)
            return 413;
        return 0;
    }

    private static async Task HandleAsync(PortableServices services,
        HttpListenerContext context, CancellationToken cancel)
    {
        // Timeout is per accepted request, not a server-wide cancellation.
        // Otherwise a half-sent POST monopolizes the sequential listener.
        using var requestDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        requestDeadline.CancelAfter(TimeSpan.FromSeconds(8));
        CancellationToken requestToken = requestDeadline.Token;
        // HttpListener's request stream may not honour cancellation while
        // waiting for a peer to send more bytes. Explicitly abort the response
        // so its native pending read can be released as well.
        using var abortOnTimeout = requestToken.Register(() =>
        {
            try { context.Response.Abort(); }
            catch (HttpListenerException) { }
            catch (ObjectDisposedException) { }
        });
        try
        {
            string path = context.Request.Url?.AbsolutePath ?? "";
            string method = context.Request.HttpMethod;
            int framing = ValidateFraming(context.Request);
            if (framing == 400 || (framing == 413 && !(method == "POST" && path == "/batch")))
            {
                context.Response.KeepAlive = false;
                await SendAsync(context.Response, framing, "text/plain",
                    framing == 400 ? "Bad Request" : "Payload Too Large", requestToken);
                return;
            }
            if (method == "GET" && path == "/health")
            {
                await SendAsync(context.Response, 200, "text/plain; charset=utf-8", "OK", requestToken);
                return;
            }
            if (method == "GET" && path == "/export_stock_json")
            {
                string json;
                lock (services) json = services.StockAsJson();
                await SendAsync(context.Response, 200, "application/json; charset=utf-8",
                    json, requestToken);
                return;
            }
            if (method == "POST" && path == "/batch")
            {
                long length = context.Request.ContentLength64;
                if (length < 0) {
                    await SendAsync(context.Response, 411, "text/plain", "Length Required", requestToken);
                    return;
                }
                if (length > MaxRequestBytes) {
                    // Permite vaciar cuerpos marginalmente mayores para que el cliente
                    // pueda recibir 413 sin un TCP RST por escritura interrumpida.
                    // Se mantiene un limite estricto de memoria y de lectura.
                    if (length <= MaxRequestBytes + 8192)
                    {
                        byte[] discarded = new byte[8192];
                        long pending = length;
                        while (pending > 0)
                        {
                            int n = await context.Request.InputStream.ReadAsync(
                                discarded.AsMemory(0, (int)Math.Min(discarded.Length, pending)), requestToken)
                                .AsTask().WaitAsync(requestToken);
                            if (n == 0) break;
                            pending -= n;
                        }
                    }
                    context.Response.KeepAlive = false;
                    await SendAsync(context.Response, 413, "text/plain", "Payload Too Large", requestToken);
                    return;
                }
                // The validated length fits in a single bounded allocation.
                // Avoid MemoryStream growth and the second full-size ToArray copy.
                byte[] input = new byte[(int)length];
                int offset = 0;
                while (offset < input.Length)
                {
                    int n = await context.Request.InputStream.ReadAsync(
                        input.AsMemory(offset, Math.Min(8192, input.Length - offset)), requestToken)
                        .AsTask().WaitAsync(requestToken);
                    if (n == 0) throw new EndOfStreamException("Peticion HTTP incompleta.");
                    offset += n;
                }
                string csv = new UTF8Encoding(false, true).GetString(input);
                using StringReader reader = new(csv);
                using StringWriter writer = new();
                lock (services) services.RunBatch(reader, writer);
                await SendAsync(context.Response, 200, "text/csv; charset=utf-8",
                    writer.ToString(), requestToken);
                return;
            }
            await SendAsync(context.Response, 404, "text/plain", "Not Found", requestToken);
        }
        catch (OperationCanceledException)
        {
            // Cancellation while reading/writing a client must not leak a response.
        }
        catch (Exception e) when (e is IOException or DecoderFallbackException or
            ArgumentException or HttpListenerException or ObjectDisposedException)
        {
            // A disconnected peer may fail during SendAsync. Retrying a 400 on
            // the already broken socket would propagate and kill the listener.
            // Only malformed requests with an intact stream deserve a 400.
            if (e is EndOfStreamException or DecoderFallbackException or ArgumentException)
            {
                try
                {
                    if (context.Response.OutputStream.CanWrite)
                        await SendAsync(context.Response, 400, "text/plain", "Bad Request", requestToken);
                }
                catch (Exception sendError) when (sendError is IOException or
                    HttpListenerException or ObjectDisposedException or OperationCanceledException)
                {
                    // The client has disconnected or the server was cancelled.
                }
            }
        }
        finally
        {
            try { context.Response.Close(); }
            catch (HttpListenerException) { }
            catch (ObjectDisposedException) { }
            catch (IOException) { /* Client disconnected during response shutdown. */ }
        }
    }

    private static async Task SendAsync(HttpListenerResponse response, int status,
        string mime, string content, CancellationToken cancel)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        response.KeepAlive = false;
        response.StatusCode = status;
        response.ContentType = mime;
        response.ContentLength64 = bytes.Length;
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["Cache-Control"] = "no-store";
        await response.OutputStream.WriteAsync(bytes, cancel);
    }
}
