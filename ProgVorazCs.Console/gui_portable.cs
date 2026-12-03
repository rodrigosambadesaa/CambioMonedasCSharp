using System.Globalization;
using System.Numerics;
using ProgVorazCs.Core;

namespace ProgVorazCs.ConsoleApp;

/// <summary>
/// Portable terminal control panel equivalent to gui_portable.c: unlike WinForms,
/// it is usable on Linux and macOS without loading any native C executable.
/// </summary>
public static class GuiPortable
{
    public static int Run(string dataRoot)
    {
        CurrencyRepository repository = new(dataRoot);
        PortableServices services = new(dataRoot);
        while (true)
        {
            System.Console.Write("GUI portable - modo (limitado/ilimitado/convertir/historial/snapshot/restaurar/reporte/json/salir): ");
            string? mode = Read();
            if (mode is null || IsExit(mode)) return 0;
            if (RunGlobal(mode, services, dataRoot)) continue;
            bool limited;
            if (ProgVorazLocale.IsLimited(mode) || mode == "b") limited = true;
            else if (ProgVorazLocale.IsUnlimited(mode) || mode == "a") limited = false;
            else { System.Console.WriteLine("Modo no valido."); continue; }

            System.Console.WriteLine("Monedas: " + string.Join(", ", repository.LoadCurrencyNames()));
            System.Console.Write("Moneda (o volver): ");
            string? requested = Read();
            if (requested is null || IsExit(requested)) return 0;
            if (requested == "volver") continue;
            string key = PortableServices.MapCurrency(requested);
            CurrencyData? currency = repository.LoadCurrency(key);
            if (currency is null || !JsonIo.IsValidCurrency(currency))
            {
                System.Console.WriteLine("Moneda inexistente o inventario inconsistente.");
                continue;
            }

            while (true)
            {
                currency = repository.LoadCurrency(key);
                if (currency is null || !JsonIo.IsValidCurrency(currency))
                {
                    System.Console.WriteLine("No se puede cargar el inventario.");
                    break;
                }
                System.Console.WriteLine("Moneda=" + key + " Modo=" + (limited ? "limitado" : "ilimitado"));
                for (int i = 0; i < currency.Denominations.Count; ++i)
                    System.Console.WriteLine((i + 1) + ") " + currency.Denominations[i] +
                        " centimos, stock=" + currency.Stock[i]);
                System.Console.Write("Accion (calcular/caja/limite/cercano/modo/anadir/quitar/especifico/resumen/historial/convertir/snapshot/restaurar/reporte/json/volver/salir): ");
                string? action = Read();
                if (action is null || IsExit(action)) return 0;
                if (action == "volver") break;
                if (RunGlobal(action, services, dataRoot)) continue;
                try
                {
                    switch (action)
                    {
                        case "calcular": Calculate(repository, currency, limited, false, false); break;
                        case "caja":
                        case "register": Calculate(repository, currency, limited, false, false, true); break;
                        case "limite": Calculate(repository, currency, limited, false, true); break;
                        case "cercano": Calculate(repository, currency, limited, true, false); break;
                        case "modo":
                            System.Console.Write("Modo (limitado/ilimitado): ");
                            string? selectedMode = Read();
                            if (selectedMode is null) return 0;
                            if (ProgVorazLocale.IsLimited(selectedMode)) limited = true;
                            else if (ProgVorazLocale.IsUnlimited(selectedMode)) limited = false;
                            else System.Console.WriteLine("Modo no valido.");
                            break;
                        case "anadir" when limited: Adjust(repository, currency, true); break;
                        case "quitar" when limited: Adjust(repository, currency, false); break;
                        case "especifico": Specific(repository, currency, limited); break;
                        case "resumen": System.Console.WriteLine(services.CurrencySummary(key)); break;
                        case "historial":
                            foreach (string line in services.History(20)) System.Console.WriteLine(line);
                            break;
                        default: System.Console.WriteLine("Accion no valida."); break;
                    }
                }
                catch (Exception ex) when (ex is IOException or ArgumentException or
                    InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
                {
                    System.Console.WriteLine("Operacion rechazada: " + ex.Message);
                }
            }
        }
    }

    // Global operations are available both before and after currency selection.
    // Reuse protected atomic export and restore methods rather than copying files
    // directly from the UI.
    private static bool RunGlobal(string action, PortableServices services, string dataRoot)
    {
        try
        {
            if (ProgVorazLocale.IsConvert(action))
                ConvertCurrency(services.Repository, dataRoot);
            else if (ProgVorazLocale.IsHistory(action))
                foreach (string line in services.History(20)) System.Console.WriteLine(line);
            else if (ProgVorazLocale.IsSnapshot(action))
            {
                services.Snapshot(Path.Combine(dataRoot, "stock_snapshot.txt"));
                System.Console.WriteLine("Snapshot creado.");
            }
            else if (ProgVorazLocale.IsRestore(action))
            {
                System.Console.Write("Confirmar restauracion (s/n): ");
                if (Read() is "s" or "si" or "yes" or "y")
                {
                    services.Restore(Path.Combine(dataRoot, "stock_snapshot.txt"));
                    System.Console.WriteLine("Stock restaurado.");
                }
            }
            else if (ProgVorazLocale.IsReport(action))
            {
                services.ExportReport(Path.Combine(dataRoot, "reporte_global.txt"));
                System.Console.WriteLine("Reporte generado.");
            }
            else if (ProgVorazLocale.IsJson(action))
            {
                services.ExportJson(Path.Combine(dataRoot, "stock_out.json"));
                System.Console.WriteLine("JSON generado.");
            }
            else return false;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or
            InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            System.Console.WriteLine("Operacion rechazada: " + ex.Message);
        }
        return true;
    }

    private static void ConvertCurrency(CurrencyRepository repository, string dataRoot)
    {
        System.Console.Write("Moneda origen: ");
        string? from = Read();
        if (from is null || IsExit(from)) return;
        if (!ReadUnsigned("Monto en centimos: ", out BigInteger amount))
            throw new ArgumentException("Importe invalido.");

        System.Console.Write("Moneda destino: ");
        string? to = Read();
        if (to is null || IsExit(to)) return;
        System.Console.Write("Usar stock destino (s/n): ");
        string? useStock = Read();
        if (useStock is null) return;

        string target = PortableServices.MapCurrency(to);
        CurrencyData currency = repository.LoadCurrency(target)
            ?? throw new ArgumentException("Moneda destino invalida.");
        if (!JsonIo.IsValidCurrency(currency))
            throw new InvalidDataException("Inventario destino invalido.");

        ExactExchangeRate rate = ExchangeRates.GetExactRateAsync(from, to, dataRoot)
            .GetAwaiter().GetResult();
        BigInteger converted = rate.ConvertCents(amount);
        bool limited = useStock is "s" or "si" or "y" or "yes";
        EnhancedChangeEngine.Answer? answer = EnhancedChangeEngine.Compute(converted,
            currency.Denominations, limited ? currency.Stock : null);
        if (answer is null)
        {
            System.Console.WriteLine("Sin solucion exacta en moneda destino.");
            return;
        }

        // Conversion never writes to the ledger, even in limited mode.
        System.Console.WriteLine("Origen=" + amount + " Destino=" + converted + " Tasa=" + rate.Text);
        for (int i = 0; i < answer.Counts.Length; ++i)
            if (!answer.Counts[i].IsZero)
                System.Console.WriteLine(currency.Denominations[i] + " x " + answer.Counts[i]);
    }

    private static string? Read() =>
        System.Console.ReadLine() is { } line ? TextKey.Normalize(line.Trim()) : null;

    private static bool IsExit(string value) => value is "salir" or "exit" or "quit";

    private static bool ReadUnsigned(string prompt, out BigInteger value)
    {
        System.Console.Write(prompt);
        string? raw = System.Console.ReadLine();
        if (raw is null) { value = BigInteger.Zero; return false; }
        return BigIntArithmetic.TryParseNonnegative(raw.Trim(), out value);
    }

    private static bool ParseCount(string text, out int value)
    {
        value = 0;
        return BigIntArithmetic.TryParseNonnegative(text, out BigInteger parsed)
            && parsed <= int.MaxValue && (value = (int)parsed) >= 0;
    }

    private static bool TryParseRange(string text, out int min, out int? max)
    {
        min = 0;
        max = null;
        if (text.Length == 0) return true;
        if (text.StartsWith('='))
        {
            if (!ParseCount(text[1..], out min)) return false;
            max = min;
            return true;
        }

        string[] fields = text.Split('-', 2);
        if (fields.Length == 1)
        {
            if (!ParseCount(fields[0], out int maximum)) return false;
            max = maximum;
            return true;
        }

        if (!ParseCount(fields[0], out min) ||
            !ParseCount(fields[1], out int upper) || min > upper)
            return false;
        max = upper;
        return true;
    }

    private static void Calculate(CurrencyRepository repository, CurrencyData currency,
        bool limited, bool nearest, bool withRange, bool cashRegister = false)
    {
        BigInteger amount;
        if (cashRegister)
        {
            if (!ReadUnsigned("Precio en centimos: ", out BigInteger price))
            {
                System.Console.WriteLine("Precio invalido.");
                return;
            }
            if (!ReadUnsigned("Pago en centimos: ", out BigInteger payment))
            {
                System.Console.WriteLine("Pago invalido.");
                return;
            }
            if (payment < price)
            {
                System.Console.WriteLine("Pago insuficiente.");
                return;
            }
            amount = BigIntArithmetic.Subtract(payment, price);
            System.Console.WriteLine("Devolucion=" + amount);
            // Payment denominations are unknown; this operation only returns
            // change. An exact payment never alters the persisted inventory.
            if (amount.IsZero) return;
        }
        else if (!ReadUnsigned("Importe en centimos: ", out amount))
        {
            System.Console.WriteLine("Importe invalido.");
            return;
        }
        int min = 0;
        int? max = null;
        if (withRange)
        {
            System.Console.Write("Rango (max, min-max, =exacto): ");
            string? range = System.Console.ReadLine();
            if (range is null) return;
            if (!TryParseRange(range.Trim(), out min, out max))
            {
                System.Console.WriteLine("Rango invalido.");
                return;
            }
        }

        EnhancedChangeEngine.Answer? answer = EnhancedChangeEngine.Compute(amount,
            currency.Denominations, limited ? currency.Stock : null, min, max, nearest);
        // If an exact solution cannot be obtained, offer the best smaller
        // result without silently mutating the persisted inventory.
        if (answer is null && !nearest)
            answer = EnhancedChangeEngine.Compute(amount, currency.Denominations,
                limited ? currency.Stock : null, min, max, nearest: true);
        if (answer is null)
        {
            System.Console.WriteLine("No existe cambio con el inventario solicitado.");
            return;
        }
        if (answer.Covered != amount)
            System.Console.WriteLine("Cambio cercano propuesto: " + answer.Covered +
                " centimos; faltante=" + (amount - answer.Covered));

        System.Console.WriteLine("Cambio calculado: " + answer.Covered +
            " centimos; piezas=" + answer.TotalCoins);
        for (int i = 0; i < answer.Counts.Length; ++i)
            if (!answer.Counts[i].IsZero)
                System.Console.WriteLine(currency.Denominations[i] + " x " + answer.Counts[i]);

        // Exact and approximate changes are previews unless explicitly
        // confirmed; unlimited mode never consumes any inventory.
        if (limited)
        {
            System.Console.Write("Confirmar consumo (s/n): ");
            if (Read() is not ("si" or "s" or "yes" or "y")) return;
        }
        if (limited && !repository.TryConsumeStock(currency.Name, answer.Counts, out _))
        {
            System.Console.WriteLine("El stock ha cambiado: operacion rechazada sin consumo parcial.");
            return;
        }
        if (limited) System.Console.WriteLine("Inventario actualizado.");
    }

    private static void Adjust(CurrencyRepository repository, CurrencyData currency, bool add)
    {
        if (!ReadUnsigned("Indice de denominacion (1-N): ", out BigInteger index) ||
            index < 1 || index > currency.Denominations.Count ||
            !ReadUnsigned("Cantidad de piezas: ", out BigInteger count))
        {
            System.Console.WriteLine("Indice o cantidad invalida.");
            return;
        }
        if (!repository.TryAdjustStock(currency.Name, (int)index - 1, count, add, out _))
        {
            System.Console.WriteLine("Operacion rechazada: stock insuficiente o conflicto.");
            return;
        }
        System.Console.WriteLine("Inventario actualizado.");
    }

    private static BigInteger[]? ReadCounts(int length, string label)
    {
        System.Console.Write(label + " (" + length + " numeros separados por coma): ");
        string? line = System.Console.ReadLine();
        if (line is null) return null;
        string[] parts = line.Split(',');
        if (parts.Length != length) return null;
        BigInteger[] result = new BigInteger[length];
        for (int i = 0; i < parts.Length; ++i)
            if (!BigIntArithmetic.TryParseNonnegative(parts[i].Trim(), out result[i]))
                return null;
        return result;
    }

    private static void Specific(CurrencyRepository repository, CurrencyData currency, bool limited)
    {
        int count = currency.Denominations.Count;
        BigInteger[]? received = ReadCounts(count, "Recibidas");
        BigInteger[]? returned = ReadCounts(count, "Devueltas");
        if (received is null || returned is null)
        {
            System.Console.WriteLine("Cantidades no validas.");
            return;
        }
        BigInteger incoming = BigInteger.Zero, outgoing = BigInteger.Zero;
        for (int i = 0; i < count; ++i)
        {
            incoming += currency.Denominations[i] * received[i];
            outgoing += currency.Denominations[i] * returned[i];
        }
        if (incoming != outgoing)
        {
            System.Console.WriteLine("Cambio especifico rechazado: valores diferentes.");
            return;
        }
        if (limited)
        {
            System.Console.Write("Confirmar intercambio (s/n): ");
            if (Read() is not ("si" or "s" or "yes" or "y")) return;
        }
        if (limited && !repository.TryExchangeStock(currency.Name, received, returned, out _))
        {
            System.Console.WriteLine("Cambio especifico rechazado: inventario insuficiente.");
            return;
        }
        System.Console.WriteLine("Cambio especifico correcto. Valor=" + incoming);
    }
}
