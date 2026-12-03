using System.Globalization;
using System.Numerics;
using ProgVorazCs.Core;

namespace ProgVorazCs.Gui;

public partial class Form1 : Form
{
    private readonly CurrencyRepository repo;
    private readonly PortableServices services;
    private readonly string root;
    private TextBox txtFxSource = null!;
    private TextBox txtFxAmount = null!;
    private CheckBox chkFxStock = null!;
    private Button btnFx = null!;

    private ComboBox cmbCurrency = null!;
    private ComboBox cmbDenomination = null!;
    private ListBox lstStock = null!;
    private ListBox lstResult = null!;
    private TextBox txtDelta = null!;
    private TextBox txtAmount = null!;
    private TextBox txtRange = null!;
    private TextBox txtPayment = null!;
    private TextBox txtReceived = null!;
    private TextBox txtReturned = null!;
    private TextBox txtBatch = null!;
    private Button btnBatchAdd = null!;
    private Button btnBatchRemove = null!;
    private CheckBox chkRegister = null!;
    private RadioButton rbLimited = null!;
    private RadioButton rbUnlimited = null!;
    private Button btnLoad = null!;
    private Button btnReload = null!;
    private Button btnAdd = null!;
    private Button btnRemove = null!;
    private Button btnCalculate = null!;

    private CurrencyData? current;
    private string currentKey = string.Empty;

    public Form1()
    {
        InitializeComponent();

        string? dataRoot = FindDataRoot();
        if (dataRoot is null)
        {
            MessageBox.Show("No se encontraron monedas.txt y stock.txt.", "Inicio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            dataRoot = Environment.CurrentDirectory;
        }

        root = dataRoot;
        services = new PortableServices(root);
        repo = services.Repository;
        BuildUi();
        ReloadCurrencies();
    }

    private void BuildUi()
    {
        Text = "ProgVoraz C# - Interfaz Grafica";
        ClientSize = new Size(1160, 800);
        AutoScroll = true;

        Label lblCurrency = new() { Left = 20, Top = 20, Width = 80, Text = "Moneda:" };
        cmbCurrency = new ComboBox { Left = 100, Top = 16, Width = 180, DropDownStyle = ComboBoxStyle.DropDownList };
        btnLoad = new Button { Left = 290, Top = 15, Width = 90, Text = "Cargar" };
        btnReload = new Button { Left = 390, Top = 15, Width = 90, Text = "Recargar" };

        rbLimited = new RadioButton { Left = 20, Top = 50, Width = 120, Text = "Stock limitado", Checked = true };
        rbUnlimited = new RadioButton { Left = 150, Top = 50, Width = 120, Text = "Stock ilimitado" };

        lstStock = new ListBox { Left = 20, Top = 80, Width = 760, Height = 200, HorizontalScrollbar = true };

        Label lblAdmin = new() { Left = 20, Top = 300, Width = 160, Text = "Panel Administrador" };
        cmbDenomination = new ComboBox { Left = 20, Top = 330, Width = 180, DropDownStyle = ComboBoxStyle.DropDownList };
        txtDelta = new TextBox { Left = 210, Top = 330, Width = 180 };
        btnAdd = new Button { Left = 400, Top = 328, Width = 90, Text = "Anadir" };
        btnRemove = new Button { Left = 500, Top = 328, Width = 90, Text = "Quitar" };

        Label lblReturn = new() { Left = 20, Top = 380, Width = 160, Text = "Panel Devolucion" };
        txtAmount = new TextBox { Left = 20, Top = 410, Width = 240 };
        btnCalculate = new Button { Left = 270, Top = 408, Width = 150, Text = "Calcular devolucion" };

        Label lblRange = new() { Left = 20, Top = 445, Width = 180, Text = "Rango (max/min-max/=exacto):" };
        txtRange = new TextBox { Left = 205, Top = 443, Width = 215 };
        chkRegister = new CheckBox { Left = 20, Top = 478, Width = 185, Text = "Caja (monto = precio)" };
        Label lblPayment = new() { Left = 210, Top = 480, Width = 55, Text = "Pago:" };
        txtPayment = new TextBox { Left = 270, Top = 477, Width = 150, Enabled = false };
        lstResult = new ListBox { Left = 20, Top = 515, Width = 760, Height = 165, HorizontalScrollbar = true };

        Label lblSpecific = new() { Left = 800, Top = 20, Width = 340, Text = "Cambio especifico" };
        Label lblReceived = new() { Left = 800, Top = 50, Width = 340, Text = "Recibidas: una cantidad por denominacion" };
        txtReceived = new TextBox { Left = 800, Top = 78, Width = 340, Height = 180, Multiline = true, ScrollBars = ScrollBars.Vertical };
        Label lblReturned = new() { Left = 800, Top = 278, Width = 340, Text = "Devueltas: mismo orden que el inventario" };
        txtReturned = new TextBox { Left = 800, Top = 305, Width = 340, Height = 180, Multiline = true, ScrollBars = ScrollBars.Vertical };
        Button btnSpecific = new() { Left = 800, Top = 500, Width = 165, Text = "Aplicar intercambio" };
        Button btnSummary = new() { Left = 975, Top = 500, Width = 165, Text = "Resumen stock" };

        Label lblBatch = new() { Left = 800, Top = 540, Width = 340, Text = "Lote: una cantidad por denominacion" };
        txtBatch = new TextBox { Left = 800, Top = 568, Width = 340 };
        btnBatchAdd = new Button { Left = 800, Top = 605, Width = 165, Text = "Anadir lote" };
        btnBatchRemove = new Button { Left = 975, Top = 605, Width = 165, Text = "Quitar lote" };

        Label lblFx = new() { Left = 20, Top = 695, Width = 340, Text = "Conversion (destino: moneda cargada)" };
        txtFxSource = new TextBox { Left = 20, Top = 722, Width = 130, PlaceholderText = "Moneda origen" };
        txtFxAmount = new TextBox { Left = 160, Top = 722, Width = 180, PlaceholderText = "Centimos" };
        chkFxStock = new CheckBox { Left = 350, Top = 722, Width = 170, Text = "Usar stock destino" };
        btnFx = new Button { Left = 530, Top = 720, Width = 130, Text = "Convertir" };

        Button btnHistory = new() { Left = 800, Top = 650, Width = 165, Text = "Historial" };
        Button btnSnapshot = new() { Left = 975, Top = 650, Width = 165, Text = "Snapshot" };
        Button btnRestore = new() { Left = 800, Top = 685, Width = 165, Text = "Restaurar" };
        Button btnReport = new() { Left = 975, Top = 685, Width = 165, Text = "Informe" };
        Button btnJson = new() { Left = 800, Top = 720, Width = 165, Text = "Exportar JSON" };

        Controls.AddRange([
            lblCurrency, cmbCurrency, btnLoad, btnReload, rbLimited, rbUnlimited,
            lstStock, lblAdmin, cmbDenomination, txtDelta, btnAdd, btnRemove,
            lblReturn, txtAmount, btnCalculate, lblRange, txtRange, chkRegister, lblPayment, txtPayment, lstResult,
            lblSpecific, lblReceived, txtReceived, lblReturned, txtReturned, btnSpecific, btnSummary, lblBatch, txtBatch, btnBatchAdd, btnBatchRemove,
            lblFx, txtFxSource, txtFxAmount, chkFxStock, btnFx, btnHistory, btnSnapshot, btnRestore, btnReport, btnJson
        ]);

        btnLoad.Click += (_, _) => LoadSelectedCurrency();
        btnReload.Click += (_, _) => ReloadCurrencies();
        btnAdd.Click += (_, _) => ApplyStockChange(add: true);
        btnRemove.Click += (_, _) => ApplyStockChange(add: false);
        btnCalculate.Click += (_, _) => CalculateChange();
        btnSpecific.Click += (_, _) => ApplySpecific();
        btnSummary.Click += (_, _) => ShowSummary();
        btnBatchAdd.Click += (_, _) => ApplyBatch(add: true);
        btnBatchRemove.Click += (_, _) => ApplyBatch(add: false);
        btnFx.Click += async (_, _) => await ConvertCurrencyAsync();
        btnHistory.Click += (_, _) => RunGlobal("history");
        btnSnapshot.Click += (_, _) => RunGlobal("snapshot");
        btnRestore.Click += (_, _) => RunGlobal("restore");
        btnReport.Click += (_, _) => RunGlobal("report");
        btnJson.Click += (_, _) => RunGlobal("json");
        chkRegister.CheckedChanged += (_, _) => txtPayment.Enabled = chkRegister.Checked;
        rbLimited.CheckedChanged += (_, _) => { lstResult.Items.Clear(); RefreshStockView(); };
        rbUnlimited.CheckedChanged += (_, _) => { lstResult.Items.Clear(); RefreshStockView(); };
    }

    private bool IsLimitedMode => rbLimited.Checked;

    private void ReloadCurrencies()
    {
        cmbCurrency.Items.Clear();
        foreach (string name in repo.LoadCurrencyNames())
        {
            cmbCurrency.Items.Add(name);
        }

        if (cmbCurrency.Items.Count > 0)
        {
            cmbCurrency.SelectedIndex = 0;
            LoadSelectedCurrency();
        }
    }

    private void LoadSelectedCurrency()
    {
        if (cmbCurrency.SelectedItem is not string selected)
        {
            return;
        }

        currentKey = TextKey.Normalize(selected);
        current = repo.LoadCurrency(currentKey);
        if (current is null || !JsonIo.IsValidCurrency(current))
        {
            current = null;
            RefreshStockView();
            MessageBox.Show("No se pudo cargar moneda/stock.", "Carga", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        lstResult.Items.Clear();
        RefreshStockView();
    }

    private void RefreshStockView()
    {
        lstStock.Items.Clear();
        cmbDenomination.Items.Clear();
        bool canEdit = current is not null && IsLimitedMode;
        txtBatch.Enabled = canEdit;
        btnBatchAdd.Enabled = canEdit;
        btnBatchRemove.Enabled = canEdit;

        if (current is null)
        {
            return;
        }

        for (int i = 0; i < current.Denominations.Count; i++)
        {
            string line = IsLimitedMode
                ? $"Denom {current.Denominations[i]} c -> stock {current.Stock[i]}"
                : $"Denom {current.Denominations[i]} c -> stock ilimitado";

            lstStock.Items.Add(line);
            cmbDenomination.Items.Add(current.Denominations[i].ToString(CultureInfo.InvariantCulture));
        }

        if (cmbDenomination.Items.Count > 0)
        {
            cmbDenomination.SelectedIndex = 0;
        }

        cmbDenomination.Enabled = IsLimitedMode;
        txtDelta.Enabled = IsLimitedMode;
        btnAdd.Enabled = IsLimitedMode;
        btnRemove.Enabled = IsLimitedMode;
    }

    private void ApplyStockChange(bool add)
    {
        if (current is null)
        {
            return;
        }

        if (!IsLimitedMode)
        {
            MessageBox.Show("El panel administrador aplica solo a stock limitado.", "Administrador", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (cmbDenomination.SelectedIndex < 0)
        {
            return;
        }

        if (!BigIntArithmetic.TryParseNonnegative(txtDelta.Text.Trim(), out BigInteger delta))
        {
            MessageBox.Show("Cantidad invalida.", "Administrador", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        int idx = cmbDenomination.SelectedIndex;
        // El valor mostrado puede ser antiguo. Comprobar y modificar la
        // versión actual del inventario dentro de una sola transacción.
        if (!repo.TryAdjustStock(currentKey, idx, delta, add,
            out List<BigInteger> persistedStock))
        {
            current.Stock = repo.LoadStock(currentKey) ?? current.Stock;
            RefreshStockView();
            MessageBox.Show("Inventario modificado por otro proceso, insuficiente o no guardado. Revise el stock y reintente.",
                "Administrador", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        current.Stock = persistedStock;
        txtDelta.Clear();
        RefreshStockView();
    }

    private static bool TryCount(string text, out int count)
    {
        count = 0;
        if (!BigIntArithmetic.TryParseNonnegative(text, out BigInteger value) ||
            value > int.MaxValue)
            return false;
        count = (int)value;
        return true;
    }

    private static bool TryRange(string text, out int minimum, out int? maximum)
    {
        minimum = 0;
        maximum = null;
        text = text.Trim();
        if (text.Length == 0) return true;
        if (text.StartsWith('='))
        {
            if (!TryCount(text[1..], out minimum)) return false;
            maximum = minimum;
            return true;
        }
        string[] fields = text.Split('-', 2);
        if (fields.Length == 1)
        {
            if (!TryCount(fields[0], out int upper)) return false;
            maximum = upper;
            return true;
        }
        if (!TryCount(fields[0], out minimum) ||
            !TryCount(fields[1], out int upperBound) || minimum > upperBound)
            return false;
        maximum = upperBound;
        return true;
    }

    private void CalculateChange()
    {
        if (current is null)
            return;

        if (!BigIntArithmetic.TryParseNonnegative(txtAmount.Text.Trim(), out BigInteger amount))
        {
            MessageBox.Show("Monto o precio invalido.", "Cambio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (chkRegister.Checked)
        {
            if (!BigIntArithmetic.TryParseNonnegative(txtPayment.Text.Trim(), out BigInteger payment) ||
                payment < amount)
            {
                MessageBox.Show("Pago invalido o inferior al precio.", "Caja", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            amount = BigIntArithmetic.Subtract(payment, amount);
        }

        if (!TryRange(txtRange.Text, out int minimum, out int? maximum))
        {
            MessageBox.Show("Rango invalido. Usa max, min-max o =exacto.", "Cambio",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // Refresh the snapshot before solving. Publication still revalidates
        // the latest ledger under its cross-process transaction lock.
        CurrencyData? latest = repo.LoadCurrency(currentKey);
        if (latest is null || !JsonIo.IsValidCurrency(latest))
        {
            MessageBox.Show("Inventario no disponible.", "Cambio", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        current = latest;
        RefreshStockView();
        lstResult.Items.Clear();
        lstResult.Items.Add($"Cambio solicitado: {amount} c");

        EnhancedChangeEngine.Answer? answer = EnhancedChangeEngine.Compute(amount,
            current.Denominations, IsLimitedMode ? current.Stock : null, minimum, maximum);
        bool exact = answer is not null;
        if (!exact)
            answer = EnhancedChangeEngine.Compute(amount, current.Denominations,
                IsLimitedMode ? current.Stock : null, minimum, maximum, nearest: true);
        if (answer is null)
        {
            lstResult.Items.Add("No existe devolucion con los parametros actuales.");
            return;
        }

        lstResult.Items.Add(exact ? $"Cambio exacto: {answer.Covered} c"
            : $"Sugerencia cercana: {answer.Covered} c; faltante: {amount - answer.Covered} c");
        for (int i = 0; i < answer.Counts.Length; ++i)
        {
            if (!answer.Counts[i].IsZero)
                lstResult.Items.Add($"{current.Denominations[i]} c -> {answer.Counts[i]}");
        }
        lstResult.Items.Add($"Total piezas: {answer.TotalCoins}");

        if (IsLimitedMode && !answer.TotalCoins.IsZero)
        {
            // The preview is read-only until the user expressly confirms.
            DialogResult confirmation = MessageBox.Show("Confirmar consumo de las monedas mostradas?",
                "Confirmar cambio", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (confirmation != DialogResult.Yes)
            {
                lstResult.Items.Add("Operacion cancelada: stock sin cambios.");
                return;
            }
            if (!repo.TryConsumeStock(currentKey, answer.Counts, out List<BigInteger> persistedStock))
            {
                lstResult.Items.Add("Operacion rechazada: inventario insuficiente o modificado.");
                MessageBox.Show("No se ha descontado ninguna moneda. Recargue el inventario.",
                    "Cambio", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            current.Stock = persistedStock;
            lstResult.Items.Add("Stock actualizado correctamente.");
        }

        txtAmount.Clear();
        txtPayment.Clear();
        RefreshStockView();
    }

    private static BigInteger[]? ParseCounts(string text, int expected)
    {
        string[] fields = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != expected)
            return null;

        BigInteger[] result = new BigInteger[expected];
        for (int i = 0; i < fields.Length; i++)
        {
            if (!BigIntArithmetic.TryParseNonnegative(fields[i], out result[i]))
                return null;
        }
        return result;
    }

    private static BigInteger TotalValue(CurrencyData currency, IReadOnlyList<BigInteger> counts)
    {
        BigInteger total = BigInteger.Zero;
        for (int i = 0; i < counts.Count; ++i)
            total += currency.Denominations[i] * counts[i];
        return total;
    }

    private void ShowSummary()
    {
        if (current is null)
            return;
        CurrencyData? latest = repo.LoadCurrency(currentKey);
        if (!JsonIo.IsValidCurrency(latest) || latest is null)
        {
            MessageBox.Show("Inventario no disponible.", "Resumen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        current = latest;
        RefreshStockView();
        lstResult.Items.Clear();
        BigInteger pieces = latest.Stock.Aggregate(BigInteger.Zero, (sum, n) => sum + n);
        lstResult.Items.Add("Moneda: " + currentKey);
        lstResult.Items.Add("Denominaciones: " + latest.Denominations.Count);
        lstResult.Items.Add("Total piezas: " + pieces);
        lstResult.Items.Add("Valor total en centimos: " + TotalValue(latest, latest.Stock));
    }

    private void ApplySpecific()
    {
        if (current is null)
            return;

        CurrencyData? latest = repo.LoadCurrency(currentKey);
        if (latest is null || !JsonIo.IsValidCurrency(latest))
        {
            MessageBox.Show("Inventario no disponible.", "Cambio especifico", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!latest.Denominations.SequenceEqual(current.Denominations))
        {
            current = latest;
            RefreshStockView();
            MessageBox.Show("Denominaciones modificadas. Revisa las cantidades introducidas.",
                "Cambio especifico", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        int count = latest.Denominations.Count;
        BigInteger[]? received = ParseCounts(txtReceived.Text, count);
        BigInteger[]? returned = ParseCounts(txtReturned.Text, count);
        if (received is null || returned is null)
        {
            MessageBox.Show("Introduce una cantidad por denominacion en cada cuadro.",
                "Cambio especifico", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        BigInteger incoming = TotalValue(latest, received);
        BigInteger outgoing = TotalValue(latest, returned);
        if (incoming != outgoing)
        {
            MessageBox.Show("Los valores monetarios deben ser iguales.",
                "Cambio especifico", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        lstResult.Items.Clear();
        lstResult.Items.Add($"Valor del intercambio: {incoming} c");
        for (int i = 0; i < count; ++i)
        {
            if (!received[i].IsZero || !returned[i].IsZero)
                lstResult.Items.Add($"{latest.Denominations[i]} c: +{received[i]} / -{returned[i]}");
        }

        if (!IsLimitedMode)
        {
            lstResult.Items.Add("Intercambio validado sin modificar stock.");
            return;
        }

        if (MessageBox.Show("Confirmar intercambio de las piezas mostradas?", "Cambio especifico",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            lstResult.Items.Add("Operacion cancelada: stock sin cambios.");
            return;
        }

        if (!repo.TryExchangeStock(currentKey, received, returned, out List<BigInteger> persisted))
        {
            lstResult.Items.Add("Intercambio rechazado: inventario insuficiente o modificado.");
            MessageBox.Show("No se ha modificado el inventario.", "Cambio especifico",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        current = latest;
        current.Stock = persisted;
        RefreshStockView();
        lstResult.Items.Add("Intercambio aplicado y stock actualizado.");
    }

    private void ApplyBatch(bool add)
    {
        if (current is null || !IsLimitedMode)
            return;

        CurrencyData? latest = repo.LoadCurrency(currentKey);
        if (latest is null || !JsonIo.IsValidCurrency(latest))
        {
            MessageBox.Show("Inventario no disponible.", "Lote", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (!latest.Denominations.SequenceEqual(current.Denominations))
        {
            current = latest;
            RefreshStockView();
            MessageBox.Show("Denominaciones modificadas. Revisa las cantidades introducidas.",
                "Lote", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        BigInteger[]? deltas = ParseCounts(txtBatch.Text, latest.Denominations.Count);
        if (deltas is null)
        {
            MessageBox.Show("Introduce una cantidad valida por denominacion.",
                "Lote", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        BigInteger total = TotalValue(latest, deltas);
        lstResult.Items.Clear();
        lstResult.Items.Add((add ? "Entrada por lote: " : "Retirada por lote: ") + total + " c");
        for (int index = 0; index < deltas.Length; ++index)
        {
            if (!deltas[index].IsZero)
                lstResult.Items.Add($"{latest.Denominations[index]} c: {(add ? "+" : "-")}{deltas[index]}");
        }

        if (total.IsZero)
        {
            lstResult.Items.Add("Lote vacio: stock sin cambios.");
            return;
        }

        if (MessageBox.Show("Confirmar todas las cantidades del lote?", "Ajuste por lote",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            lstResult.Items.Add("Operacion cancelada: stock sin cambios.");
            return;
        }

        List<BigInteger>? denominations = repo.LoadDenominations(currentKey);
        if (denominations is null || !denominations.SequenceEqual(latest.Denominations) ||
            !repo.TryAdjustStockBatch(currentKey, deltas, add, out List<BigInteger> persisted))
        {
            lstResult.Items.Add("Lote rechazado: no se ha aplicado ninguna cantidad.");
            MessageBox.Show("Inventario insuficiente o modificado.",
                "Lote", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        current = latest;
        current.Stock = persisted;
        RefreshStockView();
        lstResult.Items.Add("Lote aplicado en una sola transaccion.");
        txtBatch.Clear();
    }

    // Capture inputs before awaiting the reference-rate provider. A changed
    // currency selection invalidates the preview, not the underlying ledger.
    private async Task ConvertCurrencyAsync()
    {
        if (current is null)
            return;
        string target = currentKey;
        string source = txtFxSource.Text.Trim();
        bool limited = chkFxStock.Checked;
        if (!BigIntArithmetic.TryParseNonnegative(txtFxAmount.Text.Trim(), out BigInteger amount))
        {
            MessageBox.Show("Importe invalido.", "Conversion", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        btnFx.Enabled = false;
        try
        {
            ExactExchangeRate rate = await ExchangeRates.GetExactRateAsync(source, target, root);
            if (IsDisposed || currentKey != target)
                return;
            CurrencyData? latest = repo.LoadCurrency(target);
            if (latest is null || !JsonIo.IsValidCurrency(latest))
                throw new InvalidDataException("Inventario destino invalido.");

            BigInteger converted = rate.ConvertCents(amount);
            EnhancedChangeEngine.Answer? answer = EnhancedChangeEngine.Compute(converted,
                latest.Denominations, limited ? latest.Stock : null);
            lstResult.Items.Clear();
            lstResult.Items.Add($"Origen: {source} {amount} c");
            lstResult.Items.Add($"Destino: {target} {converted} c");
            lstResult.Items.Add("Tasa exacta: " + rate.Text);
            if (answer is null)
                lstResult.Items.Add("Sin descomposicion exacta en moneda destino.");
            else
                for (int index = 0; index < answer.Counts.Length; ++index)
                    if (!answer.Counts[index].IsZero)
                        lstResult.Items.Add($"{latest.Denominations[index]} c -> {answer.Counts[index]}");
            lstResult.Items.Add("Conversion informativa: stock sin cambios.");
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or
            InvalidOperationException or UnauthorizedAccessException or
            System.Net.Http.HttpRequestException or OperationCanceledException or FormatException)
        {
            if (!IsDisposed)
                MessageBox.Show(ex.Message, "Conversion", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed)
                btnFx.Enabled = true;
        }
    }

    // Use the protected core services for all file operations. Paths are fixed
    // inside the data root, and restoration requires explicit confirmation.
    private void RunGlobal(string operation)
    {
        try
        {
            string snapshot = Path.Combine(root, "stock_snapshot.txt");
            string message;
            switch (operation)
            {
                case "history":
                    lstResult.Items.Clear();
                    foreach (string line in services.History(100))
                        lstResult.Items.Add(line);
                    if (lstResult.Items.Count == 0)
                        lstResult.Items.Add("No hay transacciones registradas.");
                    return;
                case "snapshot":
                    services.Snapshot(snapshot);
                    message = "Snapshot creado: " + snapshot;
                    break;
                case "restore":
                    if (MessageBox.Show("Restaurar el inventario desde el snapshot?",
                        "Restaurar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        return;
                    services.Restore(snapshot);
                    LoadSelectedCurrency();
                    message = "Stock restaurado.";
                    break;
                case "report":
                    string report = Path.Combine(root, "reporte_global.txt");
                    services.ExportReport(report);
                    message = "Informe generado: " + report;
                    break;
                case "json":
                    string json = Path.Combine(root, "stock_out.json");
                    services.ExportJson(json);
                    message = "JSON generado: " + json;
                    break;
                default:
                    return;
            }
            lstResult.Items.Clear();
            lstResult.Items.Add(message);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or
            InvalidOperationException or UnauthorizedAccessException or FormatException)
        {
            MessageBox.Show(ex.Message, "Operacion rechazada",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string? FindDataRoot()
    {
        DirectoryInfo? dir = new(Environment.CurrentDirectory);
        while (dir is not null)
        {
            string monedas = Path.Combine(dir.FullName, "monedas.txt");
            string stock = Path.Combine(dir.FullName, "stock.txt");
            if (File.Exists(monedas) && File.Exists(stock))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
