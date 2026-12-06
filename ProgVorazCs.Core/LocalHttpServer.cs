using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ProgVorazCs.Core;

/// <summary>
/// Loopback-only HTTP/1.0 and HTTP/1.1 service for the native endpoints.
/// Parse raw request bytes before dispatch so ambiguous framing is not lost
/// through framework-specific header normalization. One request per socket.
/// </summary>
public static class LocalHttpServer
{
    private const int MaxRequestBytes = 1024 * 1024;
    private const int MaxHeaderBytes = 8191;
    private const int MaxConcurrentRequests = 32;
    private const int RejectionDrainBytes = 8192;
    private static readonly TimeSpan RequestDeadline = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan HeaderDeadline = TimeSpan.FromSeconds(5);

    public static async Task ServeAsync(PortableServices services, int port, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        // Finite lifetime, matching the native test hook. Count accepted
        // connections, including malformed requests and incomplete headers.
        ulong limit = 0;
        string? configuredLimit = Environment.GetEnvironmentVariable("PROGVORAZ_HTTP_MAX_REQUESTS");
        if (!string.IsNullOrEmpty(configuredLimit) &&
            (!ulong.TryParse(configuredLimit, NumberStyles.None, CultureInfo.InvariantCulture,
                out limit) || limit == 0))
        {
            throw new ArgumentException("Invalid HTTP request limit.");
        }

        TcpListener listener = new(IPAddress.Loopback, port);
        var handlers = new HashSet<Task>();
        ulong served = 0;
        listener.Start(MaxConcurrentRequests);
        try
        {
            while (!cancel.IsCancellationRequested && (limit == 0 || served < limit))
            {
                foreach (Task completed in handlers.Where(task => task.IsCompleted).ToArray())
                {
                    handlers.Remove(completed);
                    await completed;
                }

                // Bound all active sockets, including incomplete headers.
                if (handlers.Count >= MaxConcurrentRequests)
                {
                    Task completed = await Task.WhenAny(handlers);
                    handlers.Remove(completed);
                    await completed;
                }

                TcpClient client = await listener.AcceptTcpClientAsync(cancel);
                ++served;
                handlers.Add(HandleSafelyAsync(services, client, cancel));
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // Normal shutdown; linked deadlines release pending reads.
        }
        finally
        {
            listener.Stop();
            await Task.WhenAll(handlers);
        }
    }

    private static async Task HandleSafelyAsync(PortableServices services, TcpClient client,
        CancellationToken cancel)
    {
        using (client)
        {
            try
            {
                using NetworkStream stream = client.GetStream();
                using var requestDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                requestDeadline.CancelAfter(RequestDeadline);
                await HandleAsync(services, client, stream, requestDeadline.Token);
            }
            catch (Exception exception) when (exception is OperationCanceledException or
                IOException or SocketException or ObjectDisposedException)
            {
                // Disconnects, resets and deadlines are per-client events.
            }
            catch (Exception exception)
            {
                // Do not disclose untrusted request contents or abandon the listener.
                Console.Error.WriteLine("HTTP handler: " + exception.GetType().Name);
            }
        }
    }

    // Return exact header boundary and number of bytes already buffered.
    // Inspect only new bytes and their three-byte overlap with the last read.
    private static async Task<(int HeaderEnd, int Total)> ReadHeaderAsync(NetworkStream stream,
        byte[] buffer, CancellationToken requestToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(requestToken);
        deadline.CancelAfter(HeaderDeadline);
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(total), deadline.Token);
            if (read == 0)
            {
                throw new EndOfStreamException("HTTP header incomplete.");
            }

            int start = Math.Max(0, total - 3);
            total += read;
            int marker = buffer.AsSpan(start, total - start).IndexOf("\r\n\r\n"u8);
            if (marker >= 0)
            {
                return (start + marker + 4, total);
            }
        }
        throw new IOException("HTTP header exceeds limit.");
    }

    private static async Task ReadExactlyAsync(NetworkStream stream, Memory<byte> destination,
        CancellationToken token)
    {
        while (!destination.IsEmpty)
        {
            int read = await stream.ReadAsync(destination, token);
            if (read == 0)
            {
                throw new EndOfStreamException("HTTP body incomplete.");
            }
            destination = destination[read..];
        }
    }

    private static async Task FinishRejectedAsync(TcpClient client, NetworkStream stream,
        int drainBudget, TimeSpan drainTimeout, CancellationToken token)
    {
        // Half-close the write direction so an error response reaches the
        // peer even if it sent more body bytes than we were willing to read.
        client.Client.Shutdown(SocketShutdown.Send);
        using var drainDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        drainDeadline.CancelAfter(drainTimeout);
        byte[] discard = new byte[Math.Min(RejectionDrainBytes, Math.Max(1, drainBudget))];
        int remaining = drainBudget;
        try
        {
            while (remaining > 0)
            {
                int read = await stream.ReadAsync(discard.AsMemory(0,
                    Math.Min(remaining, discard.Length)), drainDeadline.Token);
                if (read == 0)
                {
                    break;
                }
                remaining -= read;
            }
        }
        catch (OperationCanceledException)
        {
            // Rejected peers cannot extend the request lifetime indefinitely.
        }
    }

    private static async Task HandleAsync(PortableServices services, TcpClient client,
        NetworkStream stream, CancellationToken token)
    {
        byte[] headerBuffer = new byte[MaxHeaderBytes];
        var (headerEnd, total) = await ReadHeaderAsync(stream, headerBuffer, token);
        int status = HttpRequestParser.Parse(headerBuffer.AsSpan(0, headerEnd),
            MaxRequestBytes, out var header);
        int bufferedBody = total - headerEnd;

        if (status != 0)
        {
            // Reply first; waiting for a rejected request body before sending
            // 413 could deadlock a client waiting for the early response.
            await SendAsync(stream, status, "text/plain", "", token);
            bool marginalOversize = status == 413 &&
                header.ContentLength <= MaxRequestBytes + RejectionDrainBytes;
            int drainBudget = marginalOversize
                ? Math.Max(0, header.ContentLength - bufferedBody) : RejectionDrainBytes;
            TimeSpan drainTimeout = marginalOversize
                ? RequestDeadline : TimeSpan.FromMilliseconds(100);
            await FinishRejectedAsync(client, stream, drainBudget, drainTimeout, token);
            return;
        }

        byte[] body = new byte[header.ContentLength];
        int copied = Math.Min(bufferedBody, body.Length);
        headerBuffer.AsSpan(headerEnd, copied).CopyTo(body);
        try
        {
            await ReadExactlyAsync(stream, body.AsMemory(copied), token);
        }
        catch (EndOfStreamException)
        {
            await SendAsync(stream, 400, "text/plain", "", token);
            return;
        }

        if (header.Method == "GET" && header.Path == "/health")
        {
            await SendAsync(stream, 200, "text/plain; charset=utf-8", "OK", token);
        }
        else if (header.Method == "GET" && header.Path == "/export_stock_json")
        {
            string json;
            lock (services)
            {
                json = services.StockAsJson();
            }
            await SendAsync(stream, 200, "application/json; charset=utf-8", json, token);
        }
        else if (header.Method == "POST" && header.Path == "/batch")
        {
            string csv;
            try
            {
                csv = new UTF8Encoding(false, true).GetString(body);
            }
            catch (DecoderFallbackException)
            {
                await SendAsync(stream, 400, "text/plain", "", token);
                return;
            }

            using StringReader reader = new(csv);
            using StringWriter writer = new();
            lock (services)
            {
                services.RunBatch(reader, writer);
            }
            await SendAsync(stream, 200, "text/csv; charset=utf-8", writer.ToString(), token);
        }
        else
        {
            await SendAsync(stream, 404, "text/plain", "Not Found", token);
        }
    }

    private static async Task SendAsync(NetworkStream stream, int status,
        string mime, string content, CancellationToken token)
    {
        string reason = status switch
        {
            200 => "OK",
            400 => "Bad Request",
            404 => "Not Found",
            411 => "Length Required",
            413 => "Payload Too Large",
            _ => throw new ArgumentOutOfRangeException(nameof(status))
        };
        byte[] body = Encoding.UTF8.GetBytes(content);
        string header = FormattableString.Invariant(
            $"HTTP/1.1 {status} {reason}\r\nContent-Type: {mime}\r\nContent-Length: {body.Length}\r\nConnection: close\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\n\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header), token);
        await stream.WriteAsync(body, token);
    }
}
