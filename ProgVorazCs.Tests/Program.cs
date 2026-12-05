using System.Numerics;
using ProgVorazCs.Core;

static void Check(bool condition, string reason)
{
    if (!condition) throw new Exception(reason);
}

static void Match(BigInteger amount, int[] values, int[]? stock, int min, int? max, bool shouldExist, int? pieces = null)
{
    var denomination = values.Select(x => new BigInteger(x)).ToArray();
    var limits = stock?.Select(x => new BigInteger(x)).ToArray();
    var answer = EnhancedChangeEngine.Compute(amount, denomination, limits, min, max);
    Check((answer is not null) == shouldExist, "existencia: " + amount);
    if (answer is null) return;
    Check(answer.Counts.Length == values.Length, "longitud incorrecta");
    Check(answer.Counts.Zip(denomination, (a, b) => a*b).Aggregate(BigInteger.Zero, (a,b) => a+b) == amount, "suma incorrecta");
    Check(answer.TotalCoins >= min && (max is null || answer.TotalCoins <= max), "rango incorrecto");
    if (pieces is not null) Check(answer.TotalCoins == pieces, "cantidad no optima");
    if (limits is not null)
        Check(answer.Counts.Zip(limits, (a,b) => a <= b).All(x => x), "inventario superado");
}


// Oráculo independiente por enumeración exhaustiva de combinaciones.
// Contrasta la DP, el inventario, el rango de piezas y el importe cercano.
static (int Covered, int Pieces)? Oracle(int amount, int[] denominations,
    int[]? stock, int minCoins, int? maxCoins, bool nearest)
{
    int bestAmount = -1;
    int bestPieces = int.MaxValue;
    void Search(int index, int covered, int pieces)
    {
        if (covered > amount || maxCoins.HasValue && pieces > maxCoins.Value) return;
        if (index == denominations.Length)
        {
            if (pieces < minCoins || covered == 0 && nearest ||
                !nearest && covered != amount) return;
            if (covered > bestAmount || covered == bestAmount && pieces < bestPieces)
            {
                bestAmount = covered;
                bestPieces = pieces;
            }
            return;
        }
        int limit = (amount - covered) / denominations[index];
        if (stock is not null) limit = Math.Min(limit, stock[index]);
        for (int count = 0; count <= limit; ++count)
            Search(index + 1, covered + count * denominations[index], pieces + count);
    }
    Search(0, 0, 0);
    return bestAmount < 0 ? null : (bestAmount, bestPieces);
}

static void ExhaustiveDifferential()
{
    Random random = new(0xC0FFEE);
    for (int iteration = 0; iteration < 80; ++iteration)
    {
        int count = random.Next(2, 6);
        int[] denominations = Enumerable.Range(1, 10).OrderBy(_ => random.Next())
            .Take(count).OrderDescending().ToArray();
        int[] stock = Enumerable.Range(0, count).Select(_ => random.Next(0, 4)).ToArray();
        int amount = random.Next(0, 25);

        foreach (bool limited in new[] { false, true })
        {
            int[]? actualStock = limited ? stock : null;
            foreach (var cfg in new[] {
                (Min:0, Max:(int?)null, Near:false),
                (Min:2, Max:(int?)4, Near:false),
                (Min:1, Max:(int?)6, Near:true)
            })
            {
                var reference = Oracle(amount, denominations, actualStock, cfg.Min, cfg.Max, cfg.Near);
                var answer = EnhancedChangeEngine.Compute(amount,
                    denominations.Select(x => (BigInteger)x).ToArray(),
                    actualStock?.Select(x => (BigInteger)x).ToArray(),
                    cfg.Min, cfg.Max, cfg.Near);
                Check((reference is not null) == (answer is not null),
                    $"Diferencial existencia iter={iteration}, cantidad={amount}, limitado={limited}");
                if (answer is null || reference is null) continue;
                Check(answer.Covered == reference.Value.Covered
                    && answer.TotalCoins == reference.Value.Pieces,
                    $"Diferencial optimizacion iter={iteration}, cantidad={amount}, limitado={limited}");
                Check(answer.Counts.Zip(denominations,
                    (pieces, value) => pieces * value).Aggregate(BigInteger.Zero, (a, b) => a+b)
                    == answer.Covered, "Diferencial reconstruccion de valor");
                if (actualStock is not null)
                    Check(answer.Counts.Zip(actualStock, (a, b) => a <= b).All(x => x),
                        "Diferencial exceso de stock");
            }
        }
    }
}

// Same deterministic 14,008 scenarios as tests/test_algorithm_boundary_oracle.c
// in the reference C project. Verify optimality independently by enumeration.
static void NativeBoundaryParity()
{
    int checkedCases = 0;
    int[] stocks = [2, 3, 4];
    for (int a = 1; a <= 5; ++a)
    for (int b = 1; b <= 5; ++b)
    for (int c = 1; c <= 5; ++c)
    {
        int[] values = [a, b, c];
        for (int amount = 0; amount <= 18; ++amount)
        for (int mode = 0; mode < 6; ++mode)
        {
            bool nearest = mode >= 4;
            if (nearest && amount == 0) continue;
            int minimum = mode is 2 or 3 ? 1 : 0;
            int maximum = mode >= 2 ? 4 : amount;
            int[]? stock = mode % 2 == 1 ? stocks : null;
            var expected = Oracle(amount, values, stock, minimum, maximum, nearest);
            var actual = EnhancedChangeEngine.Compute(amount,
                values.Select(x => (BigInteger)x).ToArray(),
                stock?.Select(x => (BigInteger)x).ToArray(),
                minimum, mode < 2 ? null : maximum, nearest);
            string label = $"native oracle mode={mode}, denominations={a},{b},{c}, amount={amount}";
            Check((actual is null) == (expected is null), label + ": existence");
            if (actual is not null && expected is not null)
            {
                Check(actual.Counts.Length == values.Length, label + ": count vector length");
                Check(actual.Counts.All(x => x >= 0), label + ": nonnegative counts");
                Check(actual.Covered == expected.Value.Covered &&
                    actual.TotalCoins == expected.Value.Pieces, label + ": optimum");
                Check(actual.Counts.Zip(values, (pieces, value) => pieces * value)
                    .Aggregate(BigInteger.Zero, (sum, value) => sum + value) == actual.Covered,
                    label + ": reconstructed total");
                if (stock is not null)
                    Check(actual.Counts.Zip(stock, (pieces, limit) => pieces <= limit).All(x => x),
                        label + ": stock");
            }
            ++checkedCases;
        }
    }

    // The eight boundary cases shared with the native C and C++ engines.
    void Boundary(int amount, int[] values, int[]? stock, int minimum, int? maximum,
        bool nearest, int covered, int count)
    {
        var actual = EnhancedChangeEngine.Compute(amount,
            values.Select(x => (BigInteger)x).ToArray(),
            stock?.Select(x => (BigInteger)x).ToArray(), minimum, maximum, nearest);
        Check(actual is not null && actual.Covered == covered && actual.TotalCoins == count,
            "native threshold parity");
        Check(actual!.Counts.Zip(values, (pieces, value) => pieces * value)
            .Aggregate(BigInteger.Zero, (sum, value) => sum + value) == covered,
            "native threshold reconstruction");
        if (stock is not null)
            Check(actual.Counts.Zip(stock, (pieces, limit) => pieces <= limit).All(x => x),
                "native threshold stock");
        ++checkedCases;
    }
    Boundary(50002, [4, 3, 1], null, 0, null, false, 50002, 12501);
    Boundary(50002, [4, 3, 1], [20000, 20000, 20000], 0, null, false, 50002, 12501);
    Boundary(50001, [50001], null, 1, 1, false, 50001, 1);
    Boundary(50001, [50001], [1], 1, 1, false, 50001, 1);
    Boundary(50001, [1], null, 0, 1, true, 1, 1);
    Boundary(50001, [1], [50001], 0, 1, true, 1, 1);
    Boundary(50001, [50000], null, 0, 1, true, 50000, 1);
    Boundary(50001, [50000], [1], 0, 1, true, 50000, 1);
    Check(checkedCases == 14008, "native boundary oracle scenario count");
    Console.WriteLine($"Native boundary audit: {checkedCases} scenarios passed.");
}

NativeBoundaryParity();
ExhaustiveDifferential();
Match(6, [4,3,1], null, 0, null, true, 2);
Match(12345, [10000,5000,2000,1000,500,200,100,50,25,10,5,1],
      null, 1, 100, true, 7); // Regresión contra el programa C original.
Match(6, [4,3,1], [1,2,1], 0, null, true, 2);
Match(8, [5,3,1], [1,0,2], 0, null, false);
Match(6, [4,3,1], null, 3, 3, true, 3);
Match(6, [4,3,1], [1,2,0], 3, 3, false);
Match(6, [4,3,1], [0,2,0], 2, 2, true, 2);
Match(6, [4,3,1], [1,1,0], 0, null, false);
Match(0, [4,3,1], null, 0, null, true, 0);
Match(BigInteger.Parse("99999999999999999999999999999999999"), [5,1], null, 0, null, true);
// For a non-canonical system greedy would return 50003 pieces: 50001 x 4 + 2 x 1.
// The globally optimal solution is 50000 x 4 + 2 x 3 = 50002 pieces.
var mediumTwoRanged = EnhancedChangeEngine.Compute(40_000,
    [new BigInteger(20_000), new BigInteger(10_000)],
    minCoins: 3, maxCoins: 3);
Check(mediumTwoRanged?.Counts.SequenceEqual([BigInteger.One, new BigInteger(2)]) == true,
    "medium two-denomination positive minimum must find nonminimal solution");
var mediumTwoStocked = EnhancedChangeEngine.Compute(40_000,
    [new BigInteger(20_000), new BigInteger(10_000)],
    [BigInteger.One, new BigInteger(2)], minCoins: 3, maxCoins: 3);
Check(mediumTwoStocked?.Counts.SequenceEqual([BigInteger.One, new BigInteger(2)]) == true,
    "medium two-denomination positive minimum respects stock");
Check(EnhancedChangeEngine.Compute(40_000,
    [new BigInteger(20_000), new BigInteger(10_000)],
    [BigInteger.One, new BigInteger(2)], minCoins: 4, maxCoins: 4) is null,
    "medium two-denomination impossible four-piece limited range");

var nonCanonicalLarge = EnhancedChangeEngine.Compute(
    200_006, [new BigInteger(4),new BigInteger(3),BigInteger.One]);
Check(nonCanonicalLarge?.TotalCoins == 50_002, "residue Dijkstra must beat greedy for large change");
Check(nonCanonicalLarge.Counts.SequenceEqual(
    [new BigInteger(50_000),new BigInteger(2),BigInteger.Zero]),
    "correct non-canonical large reconstruction");
Check(EnhancedChangeEngine.Compute(200_006,
    [new BigInteger(4),new BigInteger(3),BigInteger.One], maxCoins: 50_001) is null,
    "globally optimal lower bound for maximum coins");
// Mathematical, unbounded-amount tests for exactly two denominations:
// 7x + 4y = 200006. Maximal x in the congruence class is globally optimal.
var hugeTwo = EnhancedChangeEngine.Compute(
    200_006, [new BigInteger(7), new BigInteger(4)]);
Check(hugeTwo is not null && hugeTwo.Covered == 200_006 &&
    hugeTwo.Counts[0] * 7 + hugeTwo.Counts[1] * 4 == 200_006,
    "two-denomination Diophantine amount");
Check(hugeTwo!.Counts[0] == 28_570 && hugeTwo.Counts[1] == 4,
    "two-denomination optimum, 28570 * 7 + 4 * 4");
// A greedy large-amount solver uses one 800000 coin and fails to make
// up the missing 600000, even though 700000 + 700000 is available.
var sparseLimited = EnhancedChangeEngine.Compute(1_400_000,
    [new BigInteger(800_000),new BigInteger(700_000),new BigInteger(100_000)],
    [BigInteger.One,new BigInteger(2),BigInteger.Zero]);
Check(sparseLimited?.Counts.SequenceEqual(
    [BigInteger.Zero,new BigInteger(2),BigInteger.Zero]) == true,
    "sparse exact stock solver must find feasible change missed by greedy");
var sparseNearest = EnhancedChangeEngine.Compute(1_600_000,
    [new BigInteger(800_000),new BigInteger(700_000),new BigInteger(100_000)],
    [BigInteger.One,BigInteger.One,BigInteger.Zero], nearest: true);
Check(sparseNearest?.Covered == 1_500_000 && sparseNearest.TotalCoins == 2,
    "sparse exact closest change");
var sparseRange = EnhancedChangeEngine.Compute(1_200_000,
    [new BigInteger(800_000),new BigInteger(400_000),new BigInteger(200_000)],
    [BigInteger.One,new BigInteger(3),new BigInteger(2)], minCoins: 3, maxCoins: 3);
Check(sparseRange?.TotalCoins == 3, "sparse exact non-minimal bounded coin count");
var sparseImpossible = EnhancedChangeEngine.Compute(1_700_000,
    [new BigInteger(800_000),new BigInteger(700_000),new BigInteger(100_000)],
    [BigInteger.One,BigInteger.One,BigInteger.Zero]);
Check(sparseImpossible is null, "sparse exact no-solution certificate");

var stockTwo = EnhancedChangeEngine.Compute(
    200_006, [new BigInteger(7), new BigInteger(4)],
    [new BigInteger(28_566), new BigInteger(100)]);
Check(stockTwo?.Counts[0] == 28_566 &&
    stockTwo.Counts[1] == 11, "two-denomination bounded optimum");
Check(EnhancedChangeEngine.Compute(200_006,
    [new BigInteger(7),new BigInteger(4)],
    [new BigInteger(28_565),new BigInteger(11)]) is null,
    "bounded two-denomination no-solution");
Check(EnhancedChangeEngine.Compute(200_006,
    [new BigInteger(7),new BigInteger(4)], maxCoins: 28_573) is null,
    "minimum-coin bound proves no solution");
var rangedTwo = EnhancedChangeEngine.Compute(200_006,
    [new BigInteger(7),new BigInteger(4)], minCoins: 28_577,
    maxCoins: 28_577);
Check(rangedTwo?.Counts[0] == 28_566 && rangedTwo.Counts[1] == 11,
    "two-denomination exact coin-count interval");
var hugeWithStock = EnhancedChangeEngine.Compute(
    BigInteger.Parse("999999999999999999999999999999999999"),
    [new BigInteger(5),BigInteger.One],
    [BigInteger.Parse("199999999999999999999999999999999999"), new BigInteger(4)]);
Check(hugeWithStock is not null && hugeWithStock.Counts[1] == 4,
    "huge bounded-coin change without amount DP");

var astronomicalNonCanonical = EnhancedChangeEngine.Compute(
    BigInteger.Parse("1000000000000000000000000000000000000000006"),
    [new BigInteger(4),new BigInteger(3),BigInteger.One]);
Check(astronomicalNonCanonical is not null &&
    astronomicalNonCanonical.Counts.Zip(
        [new BigInteger(4),new BigInteger(3),BigInteger.One],
        (a,b) => a*b).Aggregate(BigInteger.Zero,(a,b)=>a+b)
    == astronomicalNonCanonical.Covered, "arbitrary precision in residue solver");

var nearest = EnhancedChangeEngine.Compute(11, [new BigInteger(6), new BigInteger(4)], nearest: true);
Check(nearest?.Covered == 10, "importe cercano incorrecto");
var unreachableNear = EnhancedChangeEngine.Compute(150_000,
    [new BigInteger(200_001)], nearest: true);
Check(unreachableNear is null, "cercano sin cambio no nulo");
var nearLarge = EnhancedChangeEngine.Compute(150_001,
    [new BigInteger(50_000)], nearest: true);
Check(nearLarge?.Covered == 150_000 && nearLarge.TotalCoins == 3,
    "cercano alto calculado con una tabla DP");

// Regression: the >200000 BigInteger route must search for the nearest
// representable partial amount, honoring limits, inventories and huge counts.
var singleNear = EnhancedChangeEngine.Compute(200_001, [new BigInteger(50_000)], nearest: true);
Check(singleNear?.Covered == 200_000 && singleNear.TotalCoins == 4,
    "single-coin BigInteger nearest above DP limit");
var singleNearLimit = EnhancedChangeEngine.Compute(200_001, [new BigInteger(50_000)],
    minCoins: 1, maxCoins: 1, nearest: true);
Check(singleNearLimit?.Covered == 50_000 && singleNearLimit.TotalCoins == 1,
    "single-coin nearest respects maximum");
var singleNearStock = EnhancedChangeEngine.Compute(200_001, [new BigInteger(50_000)],
    [new BigInteger(2)], nearest: true);
Check(singleNearStock?.Covered == 100_000 && singleNearStock.TotalCoins == 2,
    "single-coin nearest respects stock");
Check(EnhancedChangeEngine.Compute(200_001, [new BigInteger(50_000)],
    [new BigInteger(2)], minCoins: 3, nearest: true) is null,
    "single-coin minimum is impossible with stock");
Check(EnhancedChangeEngine.Compute(200_001, [new BigInteger(50_000)]) is null,
    "single-coin exact change rejects non-multiple");
var astronomicalNear = EnhancedChangeEngine.Compute(BigInteger.Pow(10, 40) + 1,
    [BigInteger.One], nearest: true);
Check(astronomicalNear?.Covered == BigInteger.Pow(10, 40) + 1 &&
    astronomicalNear.TotalCoins == BigInteger.Pow(10, 40) + 1,
    "single-coin nearest supports counts beyond size_t");



string temp = Path.Combine(Path.GetTempPath(), "progvoraz-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
try
{
    File.WriteAllText(Path.Combine(temp, "monedas.txt"), "euro\n5\n3\n1\ndolar\n10\n1\n");
    File.WriteAllText(Path.Combine(temp, "stock.txt"), "euro\n4\n2\n-1\ndolar\n1\n2\n");
    File.WriteAllText(Path.Combine(temp, "rates_stub.json"), "{\"EUR_USD\":1.09,\"USD_EUR\":0.917}");
    Check(ExchangeRates.LoadStub("EUR", "USD", temp) == 1.09m, "stub EUR USD");
    Check(ExchangeRates.LoadStub("USD", "EUR", temp) == 0.917m, "stub USD EUR");
    string stubPath = Path.Combine(temp, "rates_stub.json");
    File.WriteAllText(stubPath, "{\"EUR_USD\":1.09,\"EUR_USD\":999999}");
    try
    {
        _ = ExchangeRates.LoadStub("EUR", "USD", temp);
        throw new Exception("Duplicated JSON rate was accepted");
    }
    catch (InvalidDataException) { }
    File.WriteAllText(stubPath, "{\"EUR_USD\":" + new string('9', 20000) + "}");
    try
    {
        _ = ExchangeRates.LoadStub("EUR", "USD", temp);
        throw new Exception("Unbounded JSON rate was accepted");
    }
    catch (InvalidDataException) { }
    File.WriteAllText(stubPath, "{\"EUR_USD\":1.09,\"USD_EUR\":0.917}");
    var service = new PortableServices(temp);
    Check(service.Validate("EUR"), "validacion EUR");
    // Validacion de fronteras de bloque: no sobrescribir otra divisa.
    Check(!service.Repository.UpdateStock("euro", [0,0,0,0]), "bloque con longitud incorrecta rechazado");
    Check(service.Repository.LoadStock("dolar")!.SequenceEqual([BigInteger.One, new BigInteger(2)]),
          "no corromper stock de otra moneda");
    // Dos operaciones simultaneas no deben perder actualizaciones.
    Task<bool>[] concurrent = Enumerable.Range(0, 12).Select(i =>
        Task.Run(() => service.Repository.TryAdjustStock("euro", 0, BigInteger.One, true, out _))).ToArray();
    bool[] completed = await Task.WhenAll(concurrent);
    Check(completed.All(x => x), "incrementos concurrentes: rechazados=" +
        completed.Count(x => !x) + " stock=" + service.Repository.LoadStock("euro")![0]);
    Check(service.Repository.LoadStock("euro")![0] == 16, "sin lost updates");
    Check(!service.Repository.TryConsumeStock("euro", [17,0,0], out _), "sin stock negativo");
    Check(service.Repository.TryConsumeStock("euro", [12,0,0], out var balance),
          "consumo atomico");
    Check(balance[0] == 4, "descuento exacto");
    Check(service.Repository.TryAdjustStock("euro", 1, BigInteger.One, false, out balance),
          "administrador quita");
    Check(balance[1] == 1, "resultado de administrador");
    Check(service.Repository.TryAdjustStock("euro", 1, BigInteger.One, true, out balance),
          "administrador añade");
    Check(balance[1] == 2, "restauracion de delta");
    // Cambio especifico exacto: depositar cinco monedas de 1 y devolver una de 5.
    var exchange = SpecificExchange.Execute(service.Repository, "euro",
        [0,0,5], [1,0,0], updateStock: true);
    Check(exchange?.TotalCents == 5, "especifico valor equivalente");
    Check(exchange.CurrentStock.SequenceEqual(
        [new BigInteger(3), new BigInteger(2), new BigInteger(5)]),
        "especifico ingresa y descuenta en una transaccion");
    var snapshotExchange = service.Repository.LoadStock("euro")!.ToArray();
    Check(SpecificExchange.Execute(service.Repository, "euro",
        [0,2,0], [0,0,6], updateStock: true) is null,
        "especifico rechaza inventario insuficiente");
    Check(SpecificExchange.Execute(service.Repository, "euro",
        [0,0,1], [1,0,0], updateStock: true) is null,
        "especifico rechaza diferencia de importe");
    Check(service.Repository.LoadStock("euro")!.SequenceEqual(snapshotExchange),
        "los fallos del cambio especifico no mutan inventario");
    var unlimited = SpecificExchange.Execute(service.Repository, "euro",
        [0,0,5], [1,0,0], updateStock: false);
    Check(unlimited?.TotalCents == 5
        && service.Repository.LoadStock("euro")!.SequenceEqual(snapshotExchange),
        "especifico ilimitado sin efectos secundarios");
    Check(service.Repository.TryExchangeStock("euro",
        [1,0,0], [0,0,5], out var resetExchange), "inversa atomica");
    Check(resetExchange.SequenceEqual([new BigInteger(4),new BigInteger(2),BigInteger.Zero]),
        "restaura inventario para el resto de pruebas");
    Check(!service.Repository.TryExchangeStock("euro", [0,0,1], [1,0,0], out _),
        "direct repository exchange rejects unequal value");
    Check(service.Repository.LoadStock("euro")!.SequenceEqual(resetExchange),
        "unequal direct exchange leaves stock unchanged");
    Check(service.Repository.TryAdjustStockBatch("euro", [2,3,4], true, out var batchBalance),
        "atomic batch addition");
    Check(batchBalance.SequenceEqual([new BigInteger(6), new BigInteger(5), new BigInteger(4)]),
        "batch addition exact balance");
    Check(!service.Repository.TryAdjustStockBatch("euro", [1,6,1], false, out _),
        "batch rejects insufficient later denomination");
    Check(service.Repository.LoadStock("euro")!.SequenceEqual(batchBalance),
        "rejected batch never partially consumes stock");
    Check(service.Repository.TryAdjustStockBatch("euro", [2,3,4], false, out batchBalance),
        "atomic batch removal");
    Check(batchBalance.SequenceEqual(resetExchange), "batch restores initial balance");

    Check(CurrencyRepository.AreValidVectors([5, 3, 1], [4, 2, 0]), "valid loaded vectors");
    Check(!CurrencyRepository.AreValidVectors(null, [4, 2, 0]), "missing denomination vector");
    Check(!CurrencyRepository.AreValidVectors([5, 3, 1], null), "missing stock vector");
    Check(!CurrencyRepository.AreValidVectors([5, 3, 1], [4, 2]), "mismatched vectors");
    Check(!CurrencyRepository.AreValidVectors([5, 3, 1], [4, 2, -1]), "negative stock");
    Check(!CurrencyRepository.AreValidVectors([], []), "empty vectors");
    string denomFile = Path.Combine(temp, "monedas.txt");
    string ledgerFile = Path.Combine(temp, "stock.txt");
    string originalDenoms = File.ReadAllText(denomFile);
    byte[] originalLedger = File.ReadAllBytes(ledgerFile);
    foreach (int invalidLast in new[] { 0, 3, 9 })
    {
        File.WriteAllText(denomFile, $"euro\n5\n3\n{invalidLast}\ndolar\n10\n1\n");
        Check(service.Repository.LoadCurrency("euro") is null, "invalid denomination order/value");
        Check(!service.Repository.UpdateStock("euro", [4, 2, 0]), "replace invalid denominations");
        Check(!service.Repository.TryConsumeStock("euro", [1, 0, 0], out _),
            "consume invalid denominations");
        Check(!service.Repository.TryAdjustStock("euro", 0, 1, true, out _),
            "adjust invalid denominations");
        Check(!service.Repository.TryAdjustStockBatch("euro", [1, 0, 0], true, out _),
            "batch invalid denominations");
        Check(!service.Repository.TryExchangeStock("euro", [1, 0, 0], [1, 0, 0], out _),
            "exchange invalid denominations");
        Check(File.ReadAllBytes(ledgerFile).SequenceEqual(originalLedger),
            "failed operations preserve the persisted ledger byte for byte");
    }
    File.WriteAllText(denomFile, originalDenoms);

    Check(service.History(10).Count > 0, "historial registra operaciones de stock");
    Check(service.History(10).All(s => s.Contains("Moneda=euro")),
        "historial escrito tras commits");
    Check(service.CurrencySummary("EUR").Contains("Piezas=6"),
        "resumen exacto stock con 4+2+0 piezas");
    Check(service.CurrencySummary("EUR").Contains("ValorCentimos=26"),
        "resumen exacto valor stock");
    service.Snapshot(Path.Combine(temp, "backup.txt"));
    var data = service.Repository.LoadCurrency("euro")!;
    Check(data.Stock.SequenceEqual([new BigInteger(4), new BigInteger(2), BigInteger.Zero]), "stock -1");
    using StringReader input = new("mode,moneda,monto,range\na,EUR,6,\nb,EUR,6,\na,EUR,6,3-3\n");
    using StringWriter output = new();
    service.RunBatch(input, output);
    string csv = output.ToString();
    Check(csv.Split("OK total=2").Length - 1 == 2 && csv.Contains(",NO,"),
        "resultado de batch");
    service.ExportJson(Path.Combine(temp, "stock.json"));
    Check(File.ReadAllText(Path.Combine(temp, "stock.json")).Contains("\"nombre\": \"euro\""), "export JSON");
    service.ExportReport(Path.Combine(temp, "report.txt"));
    Check(File.ReadAllText(Path.Combine(temp, "report.txt")).Contains("valor_centimos="), "reporte");
    Check(service.Repository.UpdateStock("euro", [0, 0, 0]), "actualizar stock");
    service.Restore(Path.Combine(temp, "backup.txt"));
    Check(service.Repository.LoadStock("euro")![0] == 4, "restaurar stock");
    string damaged = Path.Combine(temp, "corrupt-backup.txt");
    File.WriteAllText(damaged, "euro\n1\n2\ndolar\n0\n0\n");
    try
    {
        service.Restore(damaged);
        throw new Exception("Restauracion corrupta aceptada");
    }
    catch (InvalidDataException) { }
    Check(service.Repository.LoadStock("euro")![0] == 4 &&
        service.Repository.LoadStock("dolar")![0] == 1,
        "restauracion invalida no modifica ninguna divisa");
    // Reject duplicate, unknown and malformed currency blocks atomically.
    string[] invalidSections = [
        "euro\n1\n2\n3\neuro\n9\n9\n9\ndolar\n1\n2\n",
        "euro\n1\n2\n3\ndolar\n1\n2\ndolar\n9\n9\n",
        "euro\n1\n2\n3\ndolar\n1\n2\nextra\n9\n",
        "euro\n1\n2\n3\ndolar\n1\n2\n-2\n",
    ];
    foreach (string malformed in invalidSections)
    {
        File.WriteAllText(damaged, malformed);
        try
        {
            service.Restore(damaged);
            throw new Exception("Snapshot con secciones ambiguas aceptado.");
        }
        catch (InvalidDataException) { }
        Check(service.Repository.LoadStock("euro")![0] == 4 &&
              service.Repository.LoadStock("dolar")![0] == 1,
              "Snapshot malformado modificó stock");
    }



    // HTTP local parity: health, stock JSON, batch CSV, 404 y request demasiado grande.
    var socket = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    socket.Start();
    int port = ((System.Net.IPEndPoint)socket.LocalEndpoint).Port;
    socket.Stop();
    using (var cancellation = new CancellationTokenSource())
    using (var client = new HttpClient(new HttpClientHandler { UseProxy = false }))
    {
        Task server = LocalHttpServer.ServeAsync(service, port, cancellation.Token);
        try
        {
            string url = "http://127.0.0.1:" + port;
            Check(await client.GetStringAsync(url + "/health") == "OK", "HTTP health");
            string stockJson = await client.GetStringAsync(url + "/export_stock_json");
            Check(stockJson.Contains("\"nombre\": \"euro\""), "HTTP JSON");
            using var batchPayload = new StringContent("mode,moneda,monto\na,euro,6\n", System.Text.Encoding.UTF8, "text/csv");
            using var response = await client.PostAsync(url + "/batch", batchPayload);
            Check(response.IsSuccessStatusCode, "HTTP batch status");
            Check((await response.Content.ReadAsStringAsync()).Contains("OK total=2"), "HTTP batch");
            using var notFound = await client.GetAsync(url + "/missing");
            Check(notFound.StatusCode == System.Net.HttpStatusCode.NotFound, "HTTP 404");
            using var oversize = new ByteArrayContent(new byte[1024 * 1024 + 1]);
            using var tooLarge = await client.PostAsync(url + "/batch", oversize);
            Check(tooLarge.StatusCode == System.Net.HttpStatusCode.RequestEntityTooLarge, "HTTP 413");
            using (var chunked = new HttpRequestMessage(HttpMethod.Post, url + "/batch"))
            {
                chunked.Headers.TransferEncodingChunked = true;
                chunked.Content = new StringContent("a,euro,6,\n");
                using var rejection = await client.SendAsync(chunked);
                Check((int)rejection.StatusCode is 400 or 411,
                    "HTTP chunked upload must be rejected by application or listener");
            }
            using (var health = await client.GetAsync(url + "/health"))
            {
                Check(health.Headers.TryGetValues("X-Content-Type-Options", out var sniff) &&
                    sniff.Contains("nosniff"), "HTTP no-sniff");
                Check(health.Headers.CacheControl?.NoStore == true, "HTTP no-store");
                Check(await health.Content.ReadAsStringAsync() == "OK", "HTTP recovery after framing error");
            }


            int? fdBefore = Directory.Exists("/proc/self/fd")
                ? Directory.EnumerateFileSystemEntries("/proc/self/fd").Count() : null;
            for (int i = 0; i < 32; i++)
            {
                using var repeated = await client.GetAsync(url + "/health");
                Check(repeated.IsSuccessStatusCode, "HTTP repeated request " + i);
            }
            // An aborted upload must not cause an unhandled send failure that
            // terminates the server and abandons future connections.
            for (int i = 0; i < 8; i++)
            {
                using var aborted = new System.Net.Sockets.TcpClient();
                await aborted.ConnectAsync("127.0.0.1", port);
                aborted.LingerState = new System.Net.Sockets.LingerOption(true, 0);
                byte[] incomplete = System.Text.Encoding.ASCII.GetBytes(
                    "POST /batch HTTP/1.1\r\nHost: localhost\r\nContent-Length: 100\r\n\r\nbad");
                await aborted.GetStream().WriteAsync(incomplete);
                // Dispose with SO_LINGER=0: the server must tolerate TCP reset.
            }
            // FIN (orderly half-close) is different from SO_LINGER=0 TCP RST.
            // This exercises incomplete body reads and their error replies.
            for (int trial = 0; trial < 12; ++trial)
            {
                using var halfClosed = new System.Net.Sockets.TcpClient();
                await halfClosed.ConnectAsync(System.Net.IPAddress.Loopback, port);
                using var network = halfClosed.GetStream();
                byte[] partial = System.Text.Encoding.ASCII.GetBytes(
                    "POST /batch HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: 1000\r\nConnection: close\r\n\r\npartial");
                await network.WriteAsync(partial);
                halfClosed.Client.Shutdown(System.Net.Sockets.SocketShutdown.Send);
            }
            // Hold a partial POST open without FIN or RST. The listener used
            // to await the remaining body indefinitely, starving /health.
            using (var stalled = new System.Net.Sockets.TcpClient())
            {
                await stalled.ConnectAsync(System.Net.IPAddress.Loopback, port);
                byte[] incompleteBody = System.Text.Encoding.ASCII.GetBytes(
                    "POST /batch HTTP/1.1\r\nHost: 127.0.0.1\r\n" +
                    "Content-Length: 1000\r\nConnection: close\r\n\r\npartial");
                await stalled.GetStream().WriteAsync(incompleteBody);
                await Task.Delay(150);
                // Health must remain responsive while the partial POST is
                // still waiting for its request deadline to expire.
                using var requestLimit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var stopwatchResponse = await client.GetAsync(url + "/health", requestLimit.Token);
                Check(stopwatchResponse.IsSuccessStatusCode,
                    "HTTP listener must recover from a stalled request body");
            }

            Check(await client.GetStringAsync(url + "/health") == "OK",
                "HTTP listener survived orderly half-closed request bodies");
            using (var finalCheck = await client.GetAsync(url + "/health"))
                Check(finalCheck.IsSuccessStatusCode, "HTTP listener survives aborted uploads");
            if (fdBefore is int initial && Directory.Exists("/proc/self/fd"))
            {
                int after = Directory.EnumerateFileSystemEntries("/proc/self/fd").Count();
                Check(after <= initial + 16,
                    "HTTP file descriptors grew without bound: " + initial + " -> " + after);
            }
        }
        finally
        {
            cancellation.Cancel();
            await server;
        }
    }
}
finally { Directory.Delete(temp, true); }
// Verify precision beyond System.Decimal's 28-29 significant digits.
string exactLiteral = "1." + new string('0', 39) + "1";
BigInteger exactAmount = BigInteger.Pow(10, 40);
ExactExchangeRate exactRate = ExactExchangeRate.Parse(exactLiteral);
Check(exactRate.ConvertCents(exactAmount) == exactAmount + 1, "40-decimal exact rate");
Check(ExactExchangeRate.Parse("0.5").ConvertCents(1) == 1, "exact half-up");
Check(ExactExchangeRate.Parse("1.25e-2", true).ConvertCents(200) == 3, "scientific half-up");
bool underflowRejected = false;
try { _ = ExactExchangeRate.Parse("1e-100", true).ToDecimal(); }
catch (InvalidDataException) { underflowRejected = true; }
Check(underflowRejected, "legacy decimal API rejects silent positive-rate underflow");
Check(ExactExchangeRate.Parse("1e-100", true).ConvertCents(BigInteger.Pow(10,100)) == 1,
    "exact rational API still accepts tiny positive rates");
foreach (string invalidRate in new[] { "0", "-1", "1.", ".1", "1.2.3", "1e2", "1 ", "01" })
{
    bool rejected = false;
    try { _ = ExactExchangeRate.Parse(invalidRate); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "invalid exact rate: " + invalidRate);
}
string exactProviderJson = "{\"base\":\"EUR\",\"quote\":\"USD\",\"rate\":" + exactLiteral + "}";
Check(ExchangeRates.ParseExactReferenceRate(System.Text.Encoding.UTF8.GetBytes(exactProviderJson),
    "EUR", "USD").ConvertCents(exactAmount) == exactAmount + 1, "exact provider JSON");
string exactStubRoot = Path.Combine(Path.GetTempPath(), "progvoraz-exact-rate-" + Guid.NewGuid());
Directory.CreateDirectory(exactStubRoot);
try
{
    File.WriteAllText(Path.Combine(exactStubRoot, "rates_stub.json"),
        "{\"EUR_USD\":" + exactLiteral + "}");
    Check(ExchangeRates.LoadExactStub("EUR", "USD", exactStubRoot).ConvertCents(exactAmount)
        == exactAmount + 1, "exact stub JSON");
    string fixture = Path.Combine(exactStubRoot, "rates_stub.json");
    string valid = "{\"EUR_USD\":1.09}";
    File.WriteAllText(fixture, valid + new string(' ', 16384 - valid.Length));
    Check(ExchangeRates.LoadExactStub("EUR","USD",exactStubRoot).ConvertCents(100) == 109,
        "stub exact byte boundary");
    foreach (string malformed in new[] {
        valid + new string(' ', 16385 - valid.Length),
        valid + "\0", "{\"wrapper\":{\"EUR_USD\":1.09}}",
        "{\"EUR_USD\":1.09,\"OTHER\":2,\"OTHER\":3}",
        "{\"EUR_USD\":1e0}", "{\"EUR_USD\":1.09,\"meta\":true}"
    })
    {
        File.WriteAllText(fixture, malformed);
        bool rejectedStub = false;
        try { _ = ExchangeRates.LoadExactStub("EUR","USD",exactStubRoot); }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException)
        { rejectedStub = true; }
        Check(rejectedStub, "malformed stub rejected");
    }
}
finally { Directory.Delete(exactStubRoot, true); }

// Offline provider-response tests, including malformed and ambiguous JSON.
Check(ExchangeRates.ParseReferenceRate(
    System.Text.Encoding.UTF8.GetBytes("""{"base":"EUR","quote":"USD","rate":1.09}"""),
    "EUR", "USD") == 1.09m, "valid reference rate");
foreach (string invalidRateReply in new[]
{
    """{"base":"EUR","quote":"USD","rate":1.09,"rate":"bad"}""",
    """{"base":"EUR","base":"EUR","quote":"USD","rate":1.09}""",
    """{"base":"EUR","quote":"GBP","rate":1.09}""",
    """{"base":"EUR","quote":"USD","rate":0}""",
    """{"base":"EUR","quote":"USD","rate":1.2.3}""",
    """{"base":"eur","quote":"USD","rate":1.09}""",
    """{"base":"EUR","quote":"USD","rate":1.09,"meta":{}}""",
    """{"base":"EUR","quote":"USD","rate":1.09,"extra":null}""",
    """{"base":"EUR","quote":"USD","rate":1.09,"x":1,"x":2}""",
    """{"base":"EUR","quote":"USD","rate":1.09}junk""",
    new string(' ', 16385)
})
{
    bool rejected = false;
    try
    {
        _ = ExchangeRates.ParseReferenceRate(
            System.Text.Encoding.UTF8.GetBytes(invalidRateReply), "EUR", "USD");
    }
    catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException)
    {
        rejected = true;
    }
    Check(rejected, "invalid reference rate was accepted");
}

Check(!JsonIo.IsValidCurrency(null), "JSON missing currency rejected");

// Standalone CSV and diagnostic modules: preserve quoting and line boundaries.
Check(CsvIo.Escape("ordinary") == "ordinary", "CSV plain field");
Check(CsvIo.Escape("a,b") == "\"a,b\"", "CSV comma");
Check(CsvIo.Escape("a\"b") == "\"a\"\"b\"", "CSV quote");
Check(CsvIo.Escape("a\rb") == "\"a\rb\"", "CSV carriage return");
Check(CsvIo.Escape("a\nb") == "\"a\nb\"", "CSV line feed");
using (var csvOutput = new StringWriter())
{
    CsvIo.WriteHeader(csvOutput, true);
    CsvIo.WriteRow(csvOutput, "a", "euro", "6", "OK", "a,b");
    Check(csvOutput.ToString().Contains("mode,currency,amount,result,note"), "CSV header");
    Check(csvOutput.ToString().Contains("a,euro,6,OK,\"a,b\""), "CSV row");
}
using (var diagnosticOutput = new StringWriter())
{
    DiagnosticLogger.Write(diagnosticOutput, "bad\r\nentry\0");
    Check(diagnosticOutput.ToString() == "bad\\r\\nentry?" + Environment.NewLine,
        "diagnostic injection prevention");
}
// A malformed late field must not leave a partial row in the output.
using (var invalidCsv = new StringWriter())
{
    bool rejected = false;
    try
    {
        CsvIo.WriteRow(invalidCsv, "valid", null!);
    }
    catch (ArgumentNullException)
    {
        rejected = true;
    }
    Check(rejected && invalidCsv.ToString().Length == 0,
        "CSV rejects null field before writing");
}
using (var closedCsv = new StringWriter())
{
    closedCsv.Close();
    bool rejected = false;
    try
    {
        CsvIo.WriteRow(closedCsv, "valid");
    }
    catch (ObjectDisposedException)
    {
        rejected = true;
    }
    Check(rejected, "CSV propagates writer failure");
}
DiagnosticLogger.Write(null, "disabled");

// Locale API parity: the original C aliases plus the existing C# normalization.
Check(ProgVorazLocale.SetFromCode("English"), "locale English");
Check(ProgVorazLocale.IsEnglish() && ProgVorazLocale.Code() == "en", "locale code");
Check(ProgVorazLocale.Translate("hola", "hello") == "hello", "locale translation");
Check(!ProgVorazLocale.SetFromCode("invalid") && ProgVorazLocale.IsEnglish(), "invalid locale preserves state");
Check(ProgVorazLocale.SetFromCode("español"), "locale Spanish");
foreach (var (alias, expected) in new (string, string)[]
{
    ("EUR", "euro"), ("euros", "euro"), ("US dollar", "dolar"), ("dólares", "dolar"),
    ("Japanese yen", "yen"), ("British pound", "libra"), ("Swiss franc", "franco_suizo"),
    ("Canadian dollar", "dolar_canadiense"), ("Australian dollar", "dolar_australiano"),
    ("Chinese yuan", "yuan_chino"), ("Mexican peso", "peso_mexicano"),
    ("custom currency", "custom_currency")
})
    Check(PortableServices.MapCurrency(alias) == expected, "currency alias " + alias);
Check(ProgVorazLocale.IsExit("QUIT") && ProgVorazLocale.IsBack("back")
    && ProgVorazLocale.IsMode("mode") && ProgVorazLocale.IsHistory("history")
    && ProgVorazLocale.IsSummary("summary") && ProgVorazLocale.IsSnapshot("snapshot")
    && ProgVorazLocale.IsRestore("restore") && ProgVorazLocale.IsReport("report")
    && ProgVorazLocale.IsJson("JSON") && ProgVorazLocale.IsConvert("convert")
    && ProgVorazLocale.IsLimited("limited") && ProgVorazLocale.IsUnlimited("unlimited")
    && ProgVorazLocale.IsAdd("añadir") && ProgVorazLocale.IsRemove("remove")
    && ProgVorazLocale.IsCalculate("calculate") && ProgVorazLocale.IsRegister("register")
    && ProgVorazLocale.IsSpecific("specific") && ProgVorazLocale.IsTraditional("traditional")
    && ProgVorazLocale.IsLimit("limit") && !ProgVorazLocale.IsExit(null), "locale command aliases");

// Native BigInteger arithmetic contract: ASCII grammar, carry and division.
Check(BigIntArithmetic.TryParseNonnegative("000123", out BigInteger parsed)
    && parsed == 123, "BigInt normalization");
foreach (string? invalidInteger in new string?[] { null, "", "-1", "+1", "1.0", "1e2", " 1", "1 ", "1\0", "١" })
    Check(!BigIntArithmetic.TryParseNonnegative(invalidInteger, out _), "BigInt strict grammar");
BigInteger carryOperand = BigInteger.Parse("99999999999999999999");
BigInteger carryProduct = BigIntArithmetic.Multiply(carryOperand, carryOperand);
Check(carryProduct.ToString() == "9999999999999999999800000000000000000001", "BigInt carry chain");
var divisionContract = BigIntArithmetic.Divide(carryProduct, carryOperand);
Check(divisionContract.Quotient == carryOperand && divisionContract.Remainder.IsZero, "BigInt divmod");

// Shared native-word division boundary oracle. The .NET implementation
// already uses arbitrary-precision BigInteger; no custom narrowing is needed.
BigInteger wordDividend = BigInteger.Parse(new string('9', 10000),
    System.Globalization.CultureInfo.InvariantCulture);
var wordDivision = BigIntArithmetic.Divide(wordDividend, 9);
Check(wordDivision.Quotient.ToString(System.Globalization.CultureInfo.InvariantCulture)
        == new string('1', 10000) && wordDivision.Remainder.IsZero,
    "10000-digit division by nine");

BigInteger wordExpected = BigInteger.Parse("123456789012345678901234567890",
    System.Globalization.CultureInfo.InvariantCulture);
foreach (BigInteger wordDivisor in new BigInteger[] { 1, uint.MaxValue, (BigInteger)uint.MaxValue + 1 })
{
    BigInteger wordRemainder = wordDivisor - 1;
    BigInteger constructedDividend = BigIntArithmetic.Add(
        BigIntArithmetic.Multiply(wordExpected, wordDivisor), wordRemainder);
    var actualWordDivision = BigIntArithmetic.Divide(constructedDividend, wordDivisor);
    Check(actualWordDivision.Quotient == wordExpected &&
          actualWordDivision.Remainder == wordRemainder,
        "word boundary quotient and remainder");
    var smallerWordDivision = BigIntArithmetic.Divide(wordRemainder, wordDivisor);
    Check(smallerWordDivision.Quotient.IsZero &&
          smallerWordDivision.Remainder == wordRemainder,
        "dividend below divisor");
}

Check(BigIntArithmetic.Add(carryOperand, 1) == BigInteger.Pow(10, 20), "BigInt addition");
Check(BigIntArithmetic.Subtract(carryOperand, carryOperand).IsZero, "BigInt subtraction");
// Match the general decimal division regression shared by C and C++.
BigInteger generalDivisor = BigInteger.Parse(new string('9', 128),
    System.Globalization.CultureInfo.InvariantCulture);
string generalQuotientText = string.Concat(Enumerable.Range(0, 300)
    .Select(i => (char)('1' + i % 9)));
BigInteger generalExpected = BigInteger.Parse(generalQuotientText,
    System.Globalization.CultureInfo.InvariantCulture);
BigInteger generalRemainder = BigIntArithmetic.Subtract(generalDivisor, 1);
BigInteger generalDividend = BigIntArithmetic.Add(
    BigIntArithmetic.Multiply(generalDivisor, generalExpected), generalRemainder);
var generalDivision = BigIntArithmetic.Divide(generalDividend, generalDivisor);
Check(generalDivision.Quotient == generalExpected &&
      generalDivision.Remainder == generalRemainder,
    "general division exact quotient and maximal remainder");
var generalBelow = BigIntArithmetic.Divide(generalRemainder, generalDivisor);
Check(generalBelow.Quotient.IsZero && generalBelow.Remainder == generalRemainder,
    "general dividend below divisor");
var generalEqual = BigIntArithmetic.Divide(generalDivisor, generalDivisor);
Check(generalEqual.Quotient.IsOne && generalEqual.Remainder.IsZero,
    "general equal operands");
Check(generalDivision.Quotient * generalDivisor + generalDivision.Remainder
      == generalDividend && generalDivision.Remainder < generalDivisor,
    "general division reconstruction invariant");

// Match the native external-oracle boundary matrix, including internal zeroes.
foreach (int boundarySize in new[] { 20, 128, 512, 2048 })
{
    BigInteger boundaryDivisor = BigInteger.Pow(10, boundarySize) - 1;
    BigInteger boundaryQuotient = BigInteger.Pow(10, boundarySize / 2 + 1) + 9;
    foreach (BigInteger boundaryRemainder in new[] { BigInteger.Zero, BigInteger.One, boundaryDivisor - 1 })
    {
        BigInteger boundaryDividend = boundaryDivisor * boundaryQuotient + boundaryRemainder;
        var actualBoundary = BigIntArithmetic.Divide(boundaryDividend, boundaryDivisor);
        Check(actualBoundary.Quotient == boundaryQuotient &&
              actualBoundary.Remainder == boundaryRemainder,
            $"general division oracle, {boundarySize} divisor digits");
        Check(actualBoundary.Quotient * boundaryDivisor + actualBoundary.Remainder == boundaryDividend
              && actualBoundary.Remainder >= 0 && actualBoundary.Remainder < boundaryDivisor,
            "general division oracle reconstruction");
    }
}
// Carry, borrow and cancellation properties matching the native decimal buffers.
// Expected values follow directly from powers of ten, not the API under test.
foreach (int arithmeticDigits in new[] { 20, 128, 512, 2048, 10000 })
{
    BigInteger power = BigInteger.Pow(10, arithmeticDigits);
    BigInteger nines = power - 1;
    Check(BigIntArithmetic.Add(nines, BigInteger.One) == power,
        $"BigInt carry over {arithmeticDigits} digits");
    Check(BigIntArithmetic.Subtract(power, BigInteger.One) == nines,
        $"BigInt borrow over {arithmeticDigits} digits");
    Check(BigIntArithmetic.Subtract(power, nines).IsOne,
        $"BigInt near-total cancellation over {arithmeticDigits} digits");
    Check(BigIntArithmetic.Subtract(nines, nines).IsZero,
        $"BigInt equal subtraction over {arithmeticDigits} digits");
    Check(BigIntArithmetic.Multiply(nines, 9) == 9 * power - 9,
        $"BigInt asymmetric product over {arithmeticDigits} digits");
    if (arithmeticDigits <= 2048)
        Check(BigIntArithmetic.Multiply(nines, nines) == power * power - 2 * power + 1,
            $"BigInt square over {arithmeticDigits} digits");
}
BigInteger enormousDenomination = BigInteger.Pow(10, 1000);
Check(BigIntArithmetic.MonetaryValue([enormousDenomination, 1],
    [enormousDenomination, 7]) == BigInteger.Pow(10, 2000) + 7,
    "BigInt monetary vector remains exact");
Check(BigIntArithmetic.MonetaryValue([5, 2, 1], [0, 0, 0]).IsZero,
    "BigInt zero monetary vector");
foreach (var invalidVector in new (BigInteger[] Denominations, BigInteger[] Counts)[]
{
    ([], []), ([5, 1], [1]), ([0], [1]), ([-1], [1]), ([1], [-1])
})
{
    bool rejected = false;
    try
    {
        BigIntArithmetic.MonetaryValue(invalidVector.Denominations, invalidVector.Counts);
    }
    catch (ArgumentException)
    {
        rejected = true;
    }
    Check(rejected, "BigInt rejects invalid monetary vector");
}
Check(BigIntArithmetic.MultiplyDecimalHalfUp(3, 0.5m) == 2, "BigInt half-up");
Check(BigIntArithmetic.MultiplyDecimalHalfUp(BigInteger.Pow(10, 1000), 1.25m)
    == 125 * BigInteger.Pow(10, 998), "BigInt 1000-digit decimal conversion");
try { BigIntArithmetic.Divide(1, 0); throw new Exception("division by zero accepted"); }
catch (DivideByZeroException) { }
try { BigIntArithmetic.Subtract(1, 2); throw new Exception("negative subtraction accepted"); }
catch (ArgumentOutOfRangeException) { }

Check(ExchangeRates.IsoCode("USD") == "USD", "ISO USD");
Check(ExchangeRates.IsoCode("franco_suizo") == "CHF", "ISO CHF");
Check(ExchangeRates.ConvertCents(100, 1.09m) == 109, "EUR USD stub");
Check(ExchangeRates.ConvertCents(109, 0.917m) == 100, "USD EUR stub");
Check(ExchangeRates.ConvertCents(1, 0.5m) == 1, "redondeo medio");
Check(ExchangeRates.ConvertCents(BigInteger.Parse("999999999999999999999999999999"), 1m)
      == BigInteger.Parse("999999999999999999999999999999"), "no pierde precision BigInt");
try
{
    _ = ExchangeRates.ConvertCents(-1, 1m);
    throw new Exception("se acepto importe negativo");
}
catch (ArgumentOutOfRangeException) {}
var twoDenomNearest = EnhancedChangeEngine.Compute(
    new BigInteger(500_001),
    [new BigInteger(50_000), new BigInteger(30_000)], nearest: true);
Check(twoDenomNearest is not null &&
      twoDenomNearest.Covered == 500_000 &&
      twoDenomNearest.Counts.SequenceEqual([new BigInteger(10), BigInteger.Zero]),
      "cambio cercano BigInt de dos denominaciones debe cubrir 500000");

var mixedNearest = EnhancedChangeEngine.Compute(
    new BigInteger(610_001),
    [new BigInteger(50_000), new BigInteger(30_000)], nearest: true);
Check(mixedNearest is not null && mixedNearest.Covered == 610_000 &&
      mixedNearest.Counts.SequenceEqual([new BigInteger(11), new BigInteger(2)]),
      "cambio cercano mixto BigInt de dos denominaciones debe minimizar piezas");

// Coprime denominations bypass normalized DP; the old two-coin path
// incorrectly returned null when the requested large amount was unreachable.
var coprimeNearest = EnhancedChangeEngine.Compute(
    new BigInteger(500_001),
    [new BigInteger(50_000), new BigInteger(29_999)], nearest: true);
Check(coprimeNearest is not null && coprimeNearest.Covered == 500_000 &&
      coprimeNearest.Counts.SequenceEqual([new BigInteger(10), BigInteger.Zero]),
      "cambio cercano BigInt de dos denominaciones coprimas");

var coprimeMixed = EnhancedChangeEngine.Compute(
    new BigInteger(610_001),
    [new BigInteger(50_000), new BigInteger(29_999)], nearest: true);
Check(coprimeMixed is not null && coprimeMixed.Covered == 609_998 &&
      coprimeMixed.Counts.SequenceEqual([new BigInteger(11), new BigInteger(2)]),
      "cambio cercano BigInt coprimo maximiza cobertura y minimiza piezas");

// The sparse exact stock engine only covers <=512 physical coins.
// This must still produce the nearest optimal change when stock is larger.
var stockedNearest = EnhancedChangeEngine.Compute(
    new BigInteger(500_001),
    [new BigInteger(50_000), new BigInteger(29_999)],
    [new BigInteger(1000), new BigInteger(1000)], nearest: true);
Check(stockedNearest is not null && stockedNearest.Covered == 500_000 &&
      stockedNearest.Counts.SequenceEqual([new BigInteger(10), BigInteger.Zero]),
      "dos denominaciones, stock>512, cercano BigInt exacto");

var cappedHighNearest = EnhancedChangeEngine.Compute(
    new BigInteger(500_001),
    [new BigInteger(50_000), new BigInteger(29_999)],
    [BigInteger.One, new BigInteger(513)], nearest: true);
Check(cappedHighNearest is not null && cappedHighNearest.Covered == 499_985 &&
      cappedHighNearest.Counts.SequenceEqual([BigInteger.One, new BigInteger(15)]),
      "dos denominaciones, stock grande y moneda mayor limitada");

var onlyLowerNearest = EnhancedChangeEngine.Compute(
    new BigInteger(500_001),
    [new BigInteger(50_000), new BigInteger(29_999)],
    [BigInteger.Zero, new BigInteger(513)], nearest: true);
Check(onlyLowerNearest is not null && onlyLowerNearest.Covered == 479_984 &&
      onlyLowerNearest.Counts.SequenceEqual([BigInteger.Zero, new BigInteger(16)]),
      "dos denominaciones, una agotada y stock>512");

// GCD=1: normalization cannot rescue this noncanonical exact change.
// Greedy needs 100,000 pieces; the mathematically optimal result needs two.
var noncanonicalGcdOne = new BigInteger[] { 800001, 700000, 100001, 1 };
var optimizedTwo = EnhancedChangeEngine.Compute(1_400_000, noncanonicalGcdOne);
Check(optimizedTwo is not null && optimizedTwo.TotalCoins == 2 &&
      optimizedTwo.Counts.SequenceEqual(new BigInteger[] { 0, 2, 0, 0 }),
      "noncanonical GCD=1 large exact change must use two 700000 coins");

var optimizedStock = EnhancedChangeEngine.Compute(1_400_000,
    noncanonicalGcdOne, new BigInteger[] { 100, 2, 100, 100 });
Check(optimizedStock is not null && optimizedStock.TotalCoins == 2 &&
      optimizedStock.Counts.SequenceEqual(new BigInteger[] { 0, 2, 0, 0 }),
      "noncanonical exact two pieces with finite inventory");

var optimizedRestrictedStock = EnhancedChangeEngine.Compute(1_400_000,
    noncanonicalGcdOne, new BigInteger[] { 0, 1, 100, 100000 });
Check(optimizedRestrictedStock is not null && optimizedRestrictedStock.TotalCoins > 2,
      "limited stock forbids reuse of the only 700000 coin");

var threeCoinsWitness = EnhancedChangeEngine.Compute(2_100_000,
    noncanonicalGcdOne, maxCoins: 3);
Check(threeCoinsWitness is not null && threeCoinsWitness.TotalCoins == 3 &&
      threeCoinsWitness.Counts[1] == 3,
      "three-piece optimality proven for huge noncanonical amount");

var fourCoinsWitness = EnhancedChangeEngine.Compute(2_800_000,
    noncanonicalGcdOne, maxCoins: 4);
Check(fourCoinsWitness is not null && fourCoinsWitness.TotalCoins == 4 &&
      fourCoinsWitness.Counts[1] == 4,
      "four-piece optimality proven for huge noncanonical amount");

// GCD=1 and all useful denominations exceed the residue/Dynamic DP cap.
// Four coins cannot pay 3,500,000 (4 * 800,001 < 3,500,000);
// five 700,000-unit coins therefore certify the global optimum.
// For <=12 pieces, any non-700000 coin contributes residue one mod
// 100000. A target divisible by 100000 therefore requires exclusively
// 700000-unit pieces, certifying the minimum of 9 or 12.
var nineCoinGcdOne = EnhancedChangeEngine.Compute(6_300_000, noncanonicalGcdOne);
Check(nineCoinGcdOne is not null && nineCoinGcdOne.TotalCoins == 9 &&
      nineCoinGcdOne.Counts.SequenceEqual(new BigInteger[] { 0, 9, 0, 0 }),
      "gcd-one nine-piece optimum");
var nineCoinStock = EnhancedChangeEngine.Compute(6_300_000,
    noncanonicalGcdOne, new BigInteger[] { 100, 12, 100, 100000 });
Check(nineCoinStock is not null && nineCoinStock.TotalCoins == 9 &&
      nineCoinStock.Counts.SequenceEqual(new BigInteger[] { 0, 9, 0, 0 }),
      "gcd-one nine-piece finite stock optimum");
var nineCoinBounded = EnhancedChangeEngine.Compute(6_300_000,
    noncanonicalGcdOne, minCoins: 9, maxCoins: 9);
Check(nineCoinBounded is not null && nineCoinBounded.TotalCoins == 9,
      "gcd-one exactly nine pieces");
// Under 21 pieces, the non-700000 denominations contribute 1 mod 100000.
// The only possible solution for these multiples of 100000 therefore
// consists exclusively of 700000-unit pieces.
var thirteenCoinGcdOne = EnhancedChangeEngine.Compute(9_100_000, noncanonicalGcdOne);
Check(thirteenCoinGcdOne is not null && thirteenCoinGcdOne.TotalCoins == 13 &&
      thirteenCoinGcdOne.Counts.SequenceEqual(new BigInteger[] { 0, 13, 0, 0 }),
      "gcd-one thirteen-piece optimality");
var thirteenCoinStock = EnhancedChangeEngine.Compute(9_100_000,
    noncanonicalGcdOne, new BigInteger[] { 100, 20, 100, 100000 });
Check(thirteenCoinStock is not null && thirteenCoinStock.TotalCoins == 13 &&
      thirteenCoinStock.Counts.SequenceEqual(new BigInteger[] { 0, 13, 0, 0 }),
      "gcd-one thirteen-piece finite stock");
var thirteenCoinExactRange = EnhancedChangeEngine.Compute(9_100_000,
    noncanonicalGcdOne, minCoins: 13, maxCoins: 13);
Check(thirteenCoinExactRange is not null && thirteenCoinExactRange.TotalCoins == 13,
      "gcd-one thirteen-piece exact range");
var twentyCoinGcdOne = EnhancedChangeEngine.Compute(14_000_000, noncanonicalGcdOne);
Check(twentyCoinGcdOne is not null && twentyCoinGcdOne.TotalCoins == 20 &&
      twentyCoinGcdOne.Counts.SequenceEqual(new BigInteger[] { 0, 20, 0, 0 }),
      "gcd-one twenty-piece optimality");
var twentyCoinStock = EnhancedChangeEngine.Compute(14_000_000,
    noncanonicalGcdOne, new BigInteger[] { 100, 20, 100, 100000 });
Check(twentyCoinStock is not null && twentyCoinStock.TotalCoins == 20 &&
      twentyCoinStock.Counts.SequenceEqual(new BigInteger[] { 0, 20, 0, 0 }),
      "gcd-one twenty-piece finite stock");
var twentyCoinExactRange = EnhancedChangeEngine.Compute(14_000_000,
    noncanonicalGcdOne, minCoins: 20, maxCoins: 20);
Check(twentyCoinExactRange is not null && twentyCoinExactRange.TotalCoins == 20,
      "gcd-one twenty-piece exact range");

var twelveCoinGcdOne = EnhancedChangeEngine.Compute(8_400_000, noncanonicalGcdOne);
Check(twelveCoinGcdOne is not null && twelveCoinGcdOne.TotalCoins == 12 &&
      twelveCoinGcdOne.Counts.SequenceEqual(new BigInteger[] { 0, 12, 0, 0 }),
      "gcd-one twelve-piece optimum");
var twelveCoinStock = EnhancedChangeEngine.Compute(8_400_000,
    noncanonicalGcdOne, new BigInteger[] { 100, 12, 100, 100000 });
Check(twelveCoinStock is not null && twelveCoinStock.TotalCoins == 12 &&
      twelveCoinStock.Counts.SequenceEqual(new BigInteger[] { 0, 12, 0, 0 }),
      "gcd-one twelve-piece finite stock optimum");

var fiveCoinGcdOne = EnhancedChangeEngine.Compute(
    3_500_000, noncanonicalGcdOne);
Check(fiveCoinGcdOne is not null && fiveCoinGcdOne.TotalCoins == 5 &&
      fiveCoinGcdOne.Counts.SequenceEqual(new BigInteger[] { 0, 5, 0, 0 }),
      "gcd-one large amount needs five coins, not greedy fallback");
var fiveCoinStock = EnhancedChangeEngine.Compute(
    3_500_000, noncanonicalGcdOne,
    new BigInteger[] { 100, 5, 100, 1000000 });
Check(fiveCoinStock is not null && fiveCoinStock.TotalCoins == 5 &&
      fiveCoinStock.Counts.SequenceEqual(new BigInteger[] { 0, 5, 0, 0 }),
      "gcd-one five-piece optimum respects finite inventory");
var fiveCoinLimited = EnhancedChangeEngine.Compute(
    3_500_000, noncanonicalGcdOne, maxCoins: 5);
Check(fiveCoinLimited is not null && fiveCoinLimited.TotalCoins == 5,
      "gcd-one five-piece optimum obeys maximum coin count");

// Nearest large BigInteger: with two pieces the exact best fit can be
// smaller than the requested amount, even when greedy exact change fails.
var twoPieceTypes = new BigInteger[] { 800_000, 700_000, 400_000 };
var twoPieceNearest = EnhancedChangeEngine.Compute(1_200_001, twoPieceTypes,
    maxCoins: 2, nearest: true);
Check(twoPieceNearest is not null && twoPieceNearest.Covered == 1_200_000 &&
      twoPieceNearest.Counts.SequenceEqual(new BigInteger[] { 1, 0, 1 }),
      "large nearest two-piece sum must not require exact change");
var twoPieceStock = EnhancedChangeEngine.Compute(1_200_001, twoPieceTypes,
    new BigInteger[] { 0, 1, 2 }, maxCoins: 2, nearest: true);
Check(twoPieceStock is not null && twoPieceStock.Covered == 1_100_000 &&
      twoPieceStock.Counts.SequenceEqual(new BigInteger[] { 0, 1, 1 }),
      "large nearest two-piece sum must respect finite stock");
var twoPieceNoDouble = EnhancedChangeEngine.Compute(700_001,
    new BigInteger[] { 600_000, 350_000, 200_000 },
    new BigInteger[] { 0, 1, 1 }, maxCoins: 2, nearest: true);
Check(twoPieceNoDouble is not null && twoPieceNoDouble.Covered == 550_000 &&
      twoPieceNoDouble.Counts.SequenceEqual(new BigInteger[] { 0, 1, 1 }),
      "single coin in inventory cannot be consumed twice");
var twoPieceMin = EnhancedChangeEngine.Compute(800_001,
    new BigInteger[] { 800_000, 400_000, 200_000 },
    minCoins: 2, maxCoins: 2, nearest: true);
Check(twoPieceMin is not null && twoPieceMin.Covered == 800_000 &&
      twoPieceMin.Counts.SequenceEqual(new BigInteger[] { 0, 2, 0 }),
      "large nearest lower coin bound must reject single-coin solution");

// The nearest large-amount route must not require an exact requested amount
// when a *minimum* number of pieces is specified (and no maximum is set).
var minimumTwoTypes = new BigInteger[] { 50_000, 49_999 };
var minimumNearest = EnhancedChangeEngine.Compute(250_001, minimumTwoTypes,
    minCoins: 5, nearest: true);
Check(minimumNearest is not null && minimumNearest.Covered == 250_000 &&
      minimumNearest.TotalCoins == 5 &&
      minimumNearest.Counts.SequenceEqual(new BigInteger[] { 5, 0 }),
      "BigInteger nearest two types with minimum five pieces");
var minimumUnreachable = EnhancedChangeEngine.Compute(200_000, minimumTwoTypes,
    minCoins: 5, nearest: true);
Check(minimumUnreachable is null,
      "nearest two types reject insufficient amount for minimum five pieces");
var minimumStillExact = EnhancedChangeEngine.Compute(250_000, minimumTwoTypes,
    minCoins: 5, nearest: true);
Check(minimumStillExact is not null && minimumStillExact.Covered == 250_000 &&
      minimumStillExact.TotalCoins == 5,
      "nearest minimum must preserve exact answers");

// Below the amount-DP threshold, a high minimum is still exact.
var smallHighMinimum = EnhancedChangeEngine.Compute(49_999,
    new BigInteger[] { 2, 1 }, minCoins: 49_999, nearest: true);
Check(smallHighMinimum is not null && smallHighMinimum.Covered == 49_999 &&
      smallHighMinimum.Counts.SequenceEqual(new BigInteger[] { 0, 49_999 }),
      "small amount with high minimum coin count");

// A maximum alone does not require the costly (sum, count) DP.
var maximumNearest = EnhancedChangeEngine.Compute(20_001,
    new BigInteger[] { 3, 7, 10 }, maxCoins: 3, nearest: true);
Check(maximumNearest is not null && maximumNearest.Covered == 30 &&
      maximumNearest.TotalCoins == 3, "nearest maximum above constrained DP cap");
var maximumStock = EnhancedChangeEngine.Compute(20_001,
    new BigInteger[] { 3, 7, 10 }, stock: new BigInteger[] { 2, 1, 1 },
    maxCoins: 3, nearest: true);
Check(maximumStock is not null && maximumStock.Covered == 20 &&
      maximumStock.TotalCoins == 3, "nearest maximum respects finite stock");
Check(EnhancedChangeEngine.Compute(20_001, new BigInteger[] { 3, 7, 10 },
    maxCoins: 3) is null, "exact maximum rejects infeasible amount");
Check(EnhancedChangeEngine.Compute(20_001, new BigInteger[] { 3, 7, 10 },
    maxCoins: 0, nearest: true) is null, "zero maximum cannot produce positive change");

// Maximum-piece DP is linear in the amount even for three or more
// denominations and very high minimum piece counts.
var manyTypesHighMinimum = EnhancedChangeEngine.Compute(49_999,
    new BigInteger[] { 1, 4, 6 }, minCoins: 49_999, nearest: true);
Check(manyTypesHighMinimum is not null && manyTypesHighMinimum.Covered == 49_999 &&
      manyTypesHighMinimum.Counts.SequenceEqual(new BigInteger[] { 49_999, 0, 0 }),
      "many denominations with high minimum uses linear-memory DP");
var boundedHighMinimum = EnhancedChangeEngine.Compute(100,
    new BigInteger[] { 1, 4, 6 }, stock: new BigInteger[] { 50, 20, 10 },
    minCoins: 30, nearest: true);
Check(boundedHighMinimum is not null && boundedHighMinimum.Covered == 100 &&
      boundedHighMinimum.TotalCoins == 30 &&
      boundedHighMinimum.Counts[0] <= 50 && boundedHighMinimum.Counts[1] <= 20 &&
      boundedHighMinimum.Counts[2] <= 10 &&
      boundedHighMinimum.Counts[0] + 4 * boundedHighMinimum.Counts[1] +
          6 * boundedHighMinimum.Counts[2] == 100,
      "bounded optimum respects stock and minimum");

var minimumTie = EnhancedChangeEngine.Compute(12, new BigInteger[] { 1, 4, 6 },
    minCoins: 1, nearest: true);
Check(minimumTie is not null && minimumTie.Covered == 12 &&
    minimumTie.TotalCoins == 2, "nearest minimum tie prefers two pieces, not twelve");
var minimumTieConstrained = EnhancedChangeEngine.Compute(12, new BigInteger[] { 1, 4, 6 },
    minCoins: 3, nearest: true);
Check(minimumTieConstrained is not null && minimumTieConstrained.Covered == 12 &&
    minimumTieConstrained.TotalCoins == 3, "nearest minimum tie prefers three feasible pieces");
var minimumTieExact = EnhancedChangeEngine.Compute(12, new BigInteger[] { 1, 4, 6 },
    minCoins: 3);
Check(minimumTieExact is not null && minimumTieExact.TotalCoins == 3,
    "exact minimum tie prefers three feasible pieces");

Console.WriteLine("OK: motor, rango, inventario, BigInteger, cercano, batch, JSON, reporte, snapshot.");

// GCD normalization must preserve optimality, inventory and nearest change
// even when the unscaled amount exceeds the regular DP threshold.
var normalizedLarge = EnhancedChangeEngine.Compute(
    1_400_000, [new BigInteger(800_000), new BigInteger(700_000), new BigInteger(100_000)]);
Check(normalizedLarge is not null && normalizedLarge.Covered == 1_400_000 &&
      normalizedLarge.TotalCoins == 2 && normalizedLarge.Counts[1] == 2,
      "large noncanonical denomination system must beat greedy");

var normalizedNearest = EnhancedChangeEngine.Compute(
    1_400_001, [new BigInteger(800_000), new BigInteger(700_000), new BigInteger(100_000)],
    nearest: true, maxCoins: 2);
Check(normalizedNearest is not null && normalizedNearest.Covered == 1_400_000 &&
      normalizedNearest.TotalCoins == 2, "closest change after common-unit normalization");

var normalizedImpossible = EnhancedChangeEngine.Compute(
    1_400_001, [new BigInteger(800_000), new BigInteger(700_000), new BigInteger(100_000)]);
Check(normalizedImpossible is null, "non-divisible exact amount must be rejected");

var normalizedStock = EnhancedChangeEngine.Compute(
    1_400_000, [new BigInteger(800_000), new BigInteger(700_000), new BigInteger(100_000)],
    [BigInteger.One, new BigInteger(2), BigInteger.Zero]);
Check(normalizedStock is not null && normalizedStock.Counts[1] == 2 &&
      normalizedStock.Counts[0] == 0, "normalized bounded change respects stock");

// A one-coin closest-change limit must be exact even when the requested amount
// is above the DP threshold and the currency has several denominations.
var oneCoinNearestLarge = EnhancedChangeEngine.Compute(
    700_001, [new BigInteger(500_000), new BigInteger(300_000), BigInteger.One],
    maxCoins: 1, nearest: true);
Check(oneCoinNearestLarge is not null &&
      oneCoinNearestLarge.Covered == 500_000 &&
      oneCoinNearestLarge.Counts.SequenceEqual(
          [BigInteger.One, BigInteger.Zero, BigInteger.Zero]),
      "closest one-coin BigInt amount must select largest eligible denomination");

var oneCoinStockLarge = EnhancedChangeEngine.Compute(
    700_001, [new BigInteger(500_000), new BigInteger(300_000), BigInteger.One],
    [BigInteger.Zero, BigInteger.One, new BigInteger(10)],
    maxCoins: 1, nearest: true);
Check(oneCoinStockLarge is not null &&
      oneCoinStockLarge.Covered == 300_000 &&
      oneCoinStockLarge.Counts.SequenceEqual(
          [BigInteger.Zero, BigInteger.One, BigInteger.Zero]),
      "closest one-coin BigInt amount must respect stock");

var oneCoinUnreachable = EnhancedChangeEngine.Compute(
    700_001, [new BigInteger(800_000), new BigInteger(900_000)],
    maxCoins: 1, nearest: true);
Check(oneCoinUnreachable is null, "closest one-coin cannot exceed amount");

var oneCoinImpossibleStock = EnhancedChangeEngine.Compute(
    BigInteger.Parse("9999999999999999999999999"),
    [new BigInteger(500_000), new BigInteger(300_000)],
    [BigInteger.Zero, BigInteger.Zero], maxCoins: 1, nearest: true);
Check(oneCoinImpossibleStock is null, "empty stock must not generate change");


// Residue graph avoids amount-sized allocations for three or more denominations.
var residueHugeAmount = BigInteger.Parse("600000000000000000000000000001");
BigInteger[] residueTypes = [6, 10, 15];
var residueHuge = EnhancedChangeEngine.Compute(residueHugeAmount, residueTypes,
    minCoins: 1, nearest: true);
Check(residueHuge is not null && residueHuge.Covered == residueHugeAmount &&
    residueHuge.Counts.SequenceEqual(new BigInteger[] {
        BigInteger.Parse("99999999999999999999999999996"), 1, 1 }),
    "residue huge exact coverage and maximum pieces");
var residueTight = EnhancedChangeEngine.Compute(6_000_001, residueTypes,
    minCoins: 1_000_000, nearest: true);
Check(residueTight is not null && residueTight.Covered == 6_000_000 &&
    residueTight.Counts.SequenceEqual(new BigInteger[] { 1_000_000, 0, 0 }),
    "residue closest feasible lower amount");
Check(EnhancedChangeEngine.Compute(6_000_001, residueTypes,
    minCoins: 1_000_001, nearest: true) is null,
    "residue impossible minimum");

// Exact large requests must not silently return the nearest smaller amount.
BigInteger[] exactResidueTypes = [6, 10, 15];
BigInteger[] exactResidueExpected = [1_000_000, 0, 0];
var exactResidue = EnhancedChangeEngine.Compute(6_000_000, exactResidueTypes,
    minCoins: 1_000_000);
Check(exactResidue is not null && exactResidue.Covered == 6_000_000 &&
    exactResidue.Counts.SequenceEqual(exactResidueExpected),
    "exact large minimum feasible");
Check(EnhancedChangeEngine.Compute(6_000_001, exactResidueTypes,
    minCoins: 1_000_000) is null, "exact must not return smaller amount");
BigInteger[] scaledResidueTypes = [600_000, 1_000_000, 1_500_000];
var scaledResidue = EnhancedChangeEngine.Compute(600_000_000_001, scaledResidueTypes,
    minCoins: 1_000_000, nearest: true);
Check(scaledResidue is not null && scaledResidue.Covered == 600_000_000_000 &&
    scaledResidue.Counts.SequenceEqual(exactResidueExpected),
    "scaled nearest large minimum feasible");
Check(EnhancedChangeEngine.Compute(600_000_000_001, scaledResidueTypes,
    minCoins: 1_000_000) is null, "scaled exact rejects remainder");
var scaledExactResidue = EnhancedChangeEngine.Compute(600_000_000_000, scaledResidueTypes,
    minCoins: 1_000_000);
Check(scaledExactResidue is not null && scaledExactResidue.Covered == 600_000_000_000 &&
    scaledExactResidue.Counts.SequenceEqual(exactResidueExpected),
    "scaled exact large minimum feasible");
