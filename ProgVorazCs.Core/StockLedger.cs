using System.Globalization;
using System.Numerics;
using System.Text;
using System.Runtime.InteropServices;

namespace ProgVorazCs.Core;

/// <summary>
/// Transacciones de inventario realizadas bajo bloqueo interproceso.
/// Las actualizaciones se hacen con reemplazo de archivo, no mediante
/// escritura truncada sobre el archivo de stock en uso.
/// </summary>
internal static class StockLedger
{
    // Use *native* open() on Unix: .NET FileStream's FileShare layer may
    // itself acquire advisory locks while opening, before our retry loop can
    // call flock. A plain POSIX fd matches the independent C++ implementation.
    private const int LockExclusive = 2, LockNonBlocking = 4, LockUnlock = 8;

    [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
    private static extern int Flock(int descriptor, int operation);

    // Darwin arm64 passes C variadic arguments on the stack, while fixed
    // P/Invoke parameters use registers. Never P/Invoke open(path, flags, mode):
    // mode can silently become 000, creating an unreadable lock file.
    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int OpenExisting(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string pathname, int flags);

    [DllImport("libc", EntryPoint = "creat", SetLastError = true)]
    private static extern int CreateNative(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string pathname, int mode);

    [DllImport("libc", EntryPoint = "close", SetLastError = true)]
    private static extern int CloseNative(int descriptor);

    private sealed class StockLease : IDisposable
    {
        private FileStream? windowsStream;
        private int unixDescriptor = -1;

        public StockLease(FileStream stream) { windowsStream = stream; }
        public StockLease(int descriptor) { unixDescriptor = descriptor; }

        public void Dispose()
        {
            if (unixDescriptor >= 0)
            {
                int fd = unixDescriptor;
                unixDescriptor = -1;
                try { _ = Flock(fd, LockUnlock); }
                finally { _ = CloseNative(fd); }
            }
            windowsStream?.Dispose();
            windowsStream = null;
        }
    }

    private static IDisposable Acquire(string path)
    {
        string lockFile = path + ".lock";
        if (OperatingSystem.IsWindows())
        {
            // C++ Windows opens its .lock file with CreateFileA share mode 0.
            for (int attempt = 0; attempt < 1000; ++attempt)
            {
                try
                {
                    return new StockLease(new FileStream(lockFile, FileMode.OpenOrCreate,
                        FileAccess.ReadWrite, FileShare.None));
                }
                catch (IOException) when (attempt < 999) { Thread.Sleep(10); }
            }
            throw new IOException("No se pudo adquirir el bloqueo Win32 de inventario.");
        }

        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("Se requiere POSIX flock o Windows.");

        // open() is invoked with TWO fixed arguments only. creat() has
        // two fixed arguments and is used only for the initial missing file.
        int descriptor = OpenExisting(lockFile, 2); // O_RDWR on POSIX.
        if (descriptor < 0 && Marshal.GetLastPInvokeError() == 2) // ENOENT
        {
            int created = CreateNative(lockFile, 0x180); // mode 0600.
            if (created >= 0)
            {
                _ = CloseNative(created);
                descriptor = OpenExisting(lockFile, 2);
            }
            else if (Marshal.GetLastPInvokeError() == 17) // EEXIST; race
                descriptor = OpenExisting(lockFile, 2);
        }
        if (descriptor < 0)
            throw new IOException("No se pudo abrir el archivo de bloqueo (errno=" +
                Marshal.GetLastPInvokeError() + ").");

        bool acquired = false;
        try
        {
            for (int attempt = 0; attempt < 1000; ++attempt)
            {
                if (Flock(descriptor, LockExclusive | LockNonBlocking) == 0)
                {
                    acquired = true;
                    return new StockLease(descriptor);
                }
                int error = Marshal.GetLastPInvokeError();
                // EWOULDBLOCK=EAGAIN on Linux (11); EWOULDBLOCK=35 on macOS.
                if (error != 11 && error != 35)
                    throw new IOException("Error POSIX flock (errno=" + error + ").");
                Thread.Sleep(10);
            }
            throw new IOException("Tiempo de espera agotado para el bloqueo compartido.");
        }
        finally
        {
            if (!acquired) _ = CloseNative(descriptor);
        }
    }

    /// <summary>
    /// Execute a complete snapshot replacement under the SAME lock as
    /// consume, exchange, adjust and absolute stock writes.
    /// </summary>
    internal static void WithExclusiveLock(string stockPath, Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        using IDisposable held = Acquire(stockPath);
        operation();
    }

    public static bool Replace(string path, string name,
        Func<IReadOnlyList<BigInteger>?> loadDenominations,
        IReadOnlyList<BigInteger> values)
    {
        return Apply(path, name, loadDenominations,
            current => values.Count == current.Length && values.All(v => v >= 0)
                ? values.ToArray() : null,
            out _);
    }

    public static bool Consume(string path, string name,
        Func<IReadOnlyList<BigInteger>?> loadDenominations,
        IReadOnlyList<BigInteger> requested, out List<BigInteger> remainder)
    {
        return Apply(path, name, loadDenominations, current =>
        {
            int expected = current.Length;
            if (requested.Count != expected || requested.Any(v => v < 0)) return null;
            for (int i = 0; i < expected; i++)
                if (requested[i] > current[i]) return null;
            return current.Select((amount, i) => amount - requested[i]).ToArray();
        }, out remainder);
    }

    /// <summary>
    /// Receive and dispense denominations within a single locked stock update.
    /// Incoming physical coins are available before outgoing coins are checked.
    /// </summary>
    public static bool Exchange(string path, string name,
        Func<IReadOnlyList<BigInteger>?> loadDenominations,
        IReadOnlyList<BigInteger> received, IReadOnlyList<BigInteger> returned,
        out List<BigInteger> updated)
    {
        return Apply(path, name, loadDenominations, current =>
        {
            // The pre-lock check in CurrencyRepository is only an early
            // rejection. Re-read and validate denominations while Apply holds
            // the shared stock lock to close the TOCTOU window.
            IReadOnlyList<BigInteger>? denominations = loadDenominations();
            if (!CurrencyRepository.AreValidDenominations(denominations) ||
                received.Count != denominations!.Count || returned.Count != denominations.Count ||
                received.Any(x => x < 0) || returned.Any(x => x < 0) ||
                BigIntArithmetic.MonetaryValue(denominations, received) !=
                    BigIntArithmetic.MonetaryValue(denominations, returned))
                return null;
            int expected = current.Length;
            BigInteger[] next = new BigInteger[expected];
            for (int i = 0; i < expected; i++)
            {
                next[i] = current[i] + received[i] - returned[i];
                if (next[i] < 0) return null;
            }
            return next;
        }, out updated);
    }

    public static bool Adjust(string path, string name,
        Func<IReadOnlyList<BigInteger>?> loadDenominations, int index,
        BigInteger delta, bool add, out List<BigInteger> updated)
    {
        return Apply(path, name, loadDenominations, current =>
        {
            int expected = current.Length;
            if (index < 0 || index >= expected || delta < 0 ||
                !add && current[index] < delta) return null;
            current[index] = add ? current[index] + delta : current[index] - delta;
            return current;
        }, out updated);
    }

    /// <summary>
    /// All quantities are calculated against the current locked ledger.
    /// A rejected denomination prevents every write in the batch.
    /// </summary>
    public static bool AdjustBatch(string path, string name,
        Func<IReadOnlyList<BigInteger>?> loadDenominations,
        IReadOnlyList<BigInteger> deltas, bool add, out List<BigInteger> updated)
    {
        return Apply(path, name, loadDenominations, current =>
        {
            int expected = current.Length;
            if (deltas.Count != expected || deltas.Any(v => v < 0))
                return null;

            BigInteger[] next = new BigInteger[expected];
            for (int i = 0; i < expected; i++)
            {
                next[i] = add ? current[i] + deltas[i] : current[i] - deltas[i];
                if (next[i] < 0)
                    return null;
            }
            return next;
        }, out updated);
    }

    private static void ReplaceAtomically(string source, string destination)
    {
        // On Windows an unrelated reader may briefly hold the existing stock
        // file without FILE_SHARE_DELETE. Retrying only the final atomic
        // replace is safe: the transaction still owns stock.txt.lock and has
        // not released or recomputed its read-modify-write state.
        for (int attempt = 0; attempt < 1000; attempt++)
        {
            try
            {
                File.Replace(source, destination, null);
                return;
            }
            catch (IOException ex) when (OperatingSystem.IsWindows() &&
                attempt < 999 && (ex.HResult & 0xFFFF) is 5 or 32 or 33)
            {
                Thread.Sleep(10);
            }
            catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows() &&
                attempt < 999)
            {
                Thread.Sleep(10);
            }
        }
        throw new IOException("No se pudo reemplazar el stock de forma atómica.");
    }

    private static bool Apply(string path, string currency,
        Func<IReadOnlyList<BigInteger>?> loadDenominations,
        Func<BigInteger[], BigInteger[]?> transform, out List<BigInteger> final)
    {
        final = [];
        // Do not call File.Exists(stock.txt) before acquiring stock.txt.lock:
        // on Windows an atomic rename can make File.Exists transiently false,
        // converting a valid concurrent transaction into a spurious rejection.
        // Acquire the shared lock first; the actual read is checked under it.
        string? staging = null;
        try
        {
            using IDisposable held = Acquire(path);
            IReadOnlyList<BigInteger>? denominations = loadDenominations();
            if (!CurrencyRepository.AreValidDenominations(denominations))
                return false;
            int expected = denominations!.Count;
            if (expected > StockTextReader.MaxDenominations)
                return false;
            string[] lines = File.ReadAllLines(path);
            if (lines.Any(line => !StockTextReader.IsBounded(line))) return false;
            string key = TextKey.Normalize(currency);
            int header = Array.FindIndex(lines, line => TextKey.Normalize(line) == key);
            if (header < 0) return false;

            int after = header + 1;
            List<BigInteger> values = [];
            while (after < lines.Length)
            {
                string token = lines[after].Trim();
                if (!StockTextReader.TryParseQuantity(token, true, out BigInteger quantity))
                    break;
                values.Add(quantity);
                after++;
            }
            // Nunca escribir sobre el encabezado de la siguiente moneda.
            if (values.Count != expected) return false;
            BigInteger[]? newValues = transform(values.ToArray());
            if (newValues is null || newValues.Length != expected ||
                newValues.Any(v => v < 0)) return false;

            for (int i = 0; i < expected; ++i)
            {
                string? encoded = StockTextReader.EncodeQuantity(newValues[i]);
                if (encoded is null) return false;
                lines[header + 1 + i] = encoded;
            }

            staging = Path.Combine(Path.GetDirectoryName(path)!,
                ".stock-" + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllLines(staging, lines, new UTF8Encoding(false));
            // File.Replace conserva el original si falla la escritura previa.
            ReplaceAtomically(staging, path);
            staging = null;
            final = newValues.ToList();
            // Igual que el C original: el historial es informativo y su fallo
            // no deshace una transacción de stock ya consolidada.
            try
            {
                string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",
                    CultureInfo.InvariantCulture) + "] Stock actualizado | Moneda=" +
                    currency.Replace('\n', '_').Replace('\r', '_') + Environment.NewLine;
                File.AppendAllText(Path.Combine(Path.GetDirectoryName(path)!, "historial.txt"),
                    line, new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            InvalidDataException or FormatException)
        {
            if (Environment.GetEnvironmentVariable("PROGVORAZ_DIAGNOSTIC_LOCKS") == "1")
                System.Console.Error.WriteLine("StockLedger " + currency + ": " + ex);
            return false;
        }
        finally
        {
            if (staging is not null && File.Exists(staging))
                File.Delete(staging);
        }
    }
}
