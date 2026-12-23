using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using Ventafacil.Domain.Entities;
using Ventafacil.Domain.Reports;

namespace Ventafacil.Desktop;

// Reportes del negocio. Solo se abren desde Configuración > Reportes:
// - Ventas y ganancias por producto, categoría, día u hora en un rango de fechas.
// - Inventario (CSV) con su valor a costo y a precio de venta.
// - Productos con bajo inventario (CSV).
public partial class MainWindow
{
    private static readonly CultureInfo MoneyCulture = CultureInfo.GetCultureInfo("es-MX");
    private SalesReport? _currentSalesReport;

    private SalesReportGrouping _selectedReportGrouping = SalesReportGrouping.Product;

    private System.Windows.Controls.Primitives.ToggleButton[] ReportGroupingToggles =>
        [ReportByProductToggle, ReportByCategoryToggle, ReportByDayToggle, ReportByHourToggle];

    private static SalesReportGrouping GroupingFor(object toggle, MainWindow window) =>
        toggle == window.ReportByCategoryToggle ? SalesReportGrouping.Category
        : toggle == window.ReportByDayToggle ? SalesReportGrouping.Day
        : toggle == window.ReportByHourToggle ? SalesReportGrouping.Hour
        : SalesReportGrouping.Product;

    private async void OpenSalesReport_Click(object sender, RoutedEventArgs e)
    {
        // El reporte forma parte de Configuración, por eso se mantiene marcado ese botón del menú.
        ShowContent(ReportsContentView, SettingsButton);
        ReportsContentView.ScrollToTop();

        // La primera vez se propone el mes en curso.
        if (ReportFromDatePicker.SelectedDate is null || ReportToDatePicker.SelectedDate is null)
            SetReportRange(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), DateTime.Today);

        await GenerateSalesReportAsync();
    }

    private void BackToReportsSettings_Click(object sender, RoutedEventArgs e)
    {
        ShowContent(SettingsContentView, SettingsButton);
        ReportsSettingsOption_Click(sender, e);
    }

    private async void ReportGrouping_Click(object sender, RoutedEventArgs e)
    {
        _selectedReportGrouping = GroupingFor(sender, this);
        foreach (var toggle in ReportGroupingToggles)
            toggle.IsChecked = toggle == sender;
        await GenerateSalesReportAsync();
    }

    private async void ReportQuickRange_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string range })
            return;

        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        switch (range)
        {
            case "Today":
                SetReportRange(today, today);
                break;
            case "Last7":
                SetReportRange(today.AddDays(-6), today);
                break;
            case "ThisMonth":
                SetReportRange(monthStart, today);
                break;
            case "LastMonth":
                SetReportRange(monthStart.AddMonths(-1), monthStart.AddDays(-1));
                break;
            case "ThisYear":
                SetReportRange(new DateTime(today.Year, 1, 1), today);
                break;
            default:
                return;
        }

        await GenerateSalesReportAsync();
    }

    private async void GenerateSalesReport_Click(object sender, RoutedEventArgs e)
    {
        await GenerateSalesReportAsync();
    }

    private void SetReportRange(DateTime from, DateTime to)
    {
        ReportFromDatePicker.SelectedDate = from;
        ReportToDatePicker.SelectedDate = to;
    }

    private async Task GenerateSalesReportAsync()
    {
        ReportStatusText.Visibility = Visibility.Collapsed;

        if (ReportFromDatePicker.SelectedDate is not { } from || ReportToDatePicker.SelectedDate is not { } to)
        {
            ShowReportError("Selecciona la fecha inicial y la fecha final.");
            return;
        }

        if (to.Date < from.Date)
        {
            ShowReportError("La fecha inicial no puede ser posterior a la fecha final.");
            return;
        }

        try
        {
            var report = await _salesRepository.GetSalesReportAsync(from, to, _selectedReportGrouping);
            ShowSalesReport(report);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"No se pudo generar el reporte de ventas.{Environment.NewLine}{exception.Message}",
                "Error al generar reporte",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void ShowReportError(string message)
    {
        ReportStatusText.Text = message;
        ReportStatusText.Visibility = Visibility.Visible;
    }

    private void ShowSalesReport(SalesReport report)
    {
        _currentSalesReport = report;

        (ReportRowsTitle.Text, ReportNameHeader.Text) = report.Grouping switch
        {
            SalesReportGrouping.Category => ("Totales por categoría", "CATEGORÍA"),
            SalesReportGrouping.Day => ("Totales por día", "DÍA"),
            SalesReportGrouping.Hour => ("Totales por hora del día", "HORA"),
            _ => ("Totales por producto", "PRODUCTO")
        };

        ReportRowsList.ItemsSource = report.Rows;
        ReportTotalText.Text = report.Total.ToString("C2", MoneyCulture);
        ReportAverageTicketText.Text = $"Ticket promedio: {report.AverageTicket.ToString("C2", MoneyCulture)}";
        ReportProfitText.Text = report.Profit.ToString("C2", MoneyCulture);
        ReportMarginText.Text = $"Margen: {report.Margin.ToString("P1", MoneyCulture)}";
        ReportSalesCountText.Text = report.SalesCount.ToString("N0", MoneyCulture);
        ReportQuantityText.Text = report.Quantity.ToString("N0", MoneyCulture);
        ReportEstimatedCostText.Text = report.ItemsWithEstimatedCost > 0
            ? $"La ganancia de {report.ItemsWithEstimatedCost.ToString("N0", MoneyCulture)} artículo(s) vendidos antes de esta versión se calcula con el costo actual del producto, porque esas ventas no guardaron su costo."
            : string.Empty;
        ReportEstimatedCostText.Visibility = report.ItemsWithEstimatedCost > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        ReportEmptyText.Visibility = report.Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ExportSalesReportButton.IsEnabled = report.Rows.Count > 0;
    }

    private async void ExportSalesReport_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSalesReport is not { } report)
            return;

        var byProduct = report.Grouping == SalesReportGrouping.Product;
        var (fileKey, nameHeader) = report.Grouping switch
        {
            SalesReportGrouping.Category => ("categoria", "Categoría"),
            SalesReportGrouping.Day => ("dia", "Día"),
            SalesReportGrouping.Hour => ("hora", "Hora"),
            _ => ("producto", "Producto")
        };
        var dialog = new SaveFileDialog
        {
            Title = "Guardar reporte de ventas",
            FileName = $"ventas-{fileKey}-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.csv",
            Filter = "Archivo CSV (*.csv)|*.csv",
            DefaultExt = ".csv",
            AddExtension = true
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var rows = new List<string>
            {
                byProduct
                    ? $"{nameHeader},Categoría,Ventas,Cantidad,Porcentaje,Total,Costo,Ganancia"
                    : $"{nameHeader},Ventas,Cantidad,Porcentaje,Total,Costo,Ganancia"
            };

            rows.AddRange(report.Rows.Select(row =>
            {
                var values = new List<string> { CsvField(row.Name) };
                if (byProduct)
                    values.Add(CsvField(row.Category));
                values.Add(row.SalesCount.ToString(CultureInfo.InvariantCulture));
                values.Add(row.Quantity.ToString(CultureInfo.InvariantCulture));
                values.Add((row.Share * 100m).ToString("F2", CultureInfo.InvariantCulture));
                values.Add(row.Total.ToString("F2", CultureInfo.InvariantCulture));
                values.Add(row.Cost.ToString("F2", CultureInfo.InvariantCulture));
                values.Add(row.Profit.ToString("F2", CultureInfo.InvariantCulture));
                return string.Join(",", values);
            }));

            var totalRow = new List<string> { CsvField("Total") };
            if (byProduct)
                totalRow.Add(CsvField(null));
            totalRow.Add(report.SalesCount.ToString(CultureInfo.InvariantCulture));
            totalRow.Add(report.Quantity.ToString(CultureInfo.InvariantCulture));
            totalRow.Add(report.Total == 0 ? "0.00" : "100.00");
            totalRow.Add(report.Total.ToString("F2", CultureInfo.InvariantCulture));
            totalRow.Add(report.Cost.ToString("F2", CultureInfo.InvariantCulture));
            totalRow.Add(report.Profit.ToString("F2", CultureInfo.InvariantCulture));
            rows.Add(string.Join(",", totalRow));

            rows.Add(string.Empty);
            rows.Add($"{CsvField("Periodo")},{CsvField($"{report.From:dd/MM/yyyy} - {report.To:dd/MM/yyyy}")}");
            rows.Add($"{CsvField("Ticket promedio")},{report.AverageTicket.ToString("F2", CultureInfo.InvariantCulture)}");
            rows.Add($"{CsvField("Margen (%)")},{(report.Margin * 100m).ToString("F2", CultureInfo.InvariantCulture)}");
            if (report.ItemsWithEstimatedCost > 0)
                rows.Add($"{CsvField("Nota")},{CsvField($"{report.ItemsWithEstimatedCost} artículo(s) vendidos antes de guardar el costo usan el costo actual del producto.")}");

            await File.WriteAllLinesAsync(dialog.FileName, rows, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            MessageBox.Show(
                $"El reporte se guardó correctamente en:{Environment.NewLine}{dialog.FileName}",
                "Reporte creado",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"No se pudo guardar el reporte de ventas.{Environment.NewLine}{exception.Message}",
                "Error al crear reporte",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    /// <summary>Valor de las existencias de un producto usando el costo o el precio de cada talla.</summary>
    private static decimal InventoryValue(Product product, Func<ProductSize?, decimal> unitValue) =>
        product.HasSizes && product.Sizes.Count > 0
            ? product.Sizes.Sum(size => Math.Max(0, size.Stock) * unitValue(size))
            : Math.Max(0, product.Stock) * unitValue(null);

    private async void CreateLowStockReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var products = await _productsRepository.GetAllAsync();

            // Una fila por producto sin tallas, o por cada talla en el mínimo o por debajo.
            var lowStock = products
                .Where(product => product.IsActive)
                .SelectMany(product => product.HasSizes && product.Sizes.Count > 0
                    ? product.Sizes
                        .OrderBy(size => size.SortOrder)
                        .Where(size => size.Stock <= product.GetMinStock(size))
                        .Select(size => (Product: product, Size: (ProductSize?)size,
                            Stock: size.Stock, MinStock: product.GetMinStock(size)))
                    : product.Stock <= product.MinStock
                        ? [(Product: product, Size: (ProductSize?)null, Stock: product.Stock, MinStock: product.MinStock)]
                        : [])
                .OrderBy(entry => entry.Stock - entry.MinStock)
                .ThenBy(entry => entry.Product.Name)
                .ToList();

            if (lowStock.Count == 0)
            {
                MessageBox.Show(
                    "Ningún producto activo está en su mínimo de inventario o por debajo.",
                    "Inventario suficiente",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = "Guardar reporte de bajo inventario",
                FileName = $"bajo-inventario-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
                Filter = "Archivo CSV (*.csv)|*.csv",
                DefaultExt = ".csv",
                AddExtension = true
            };

            if (dialog.ShowDialog(this) != true)
                return;

            var rows = new List<string>
            {
                "Producto,Talla,Código de barras,Categoría,Existencia,Mínimo de inventario,Faltante,Costo unitario,Costo de reponer"
            };

            rows.AddRange(lowStock.Select(entry =>
            {
                // Se sugiere reponer hasta el doble del mínimo (al menos una pieza).
                var missing = Math.Max(1, entry.MinStock * 2 - entry.Stock);
                var unitCost = entry.Product.GetCost(entry.Size);
                return string.Join(",",
                    CsvField(entry.Product.Name),
                    CsvField(entry.Size?.Name),
                    CsvField(entry.Size?.Barcode ?? entry.Product.Barcode),
                    CsvField(entry.Product.Category),
                    entry.Stock.ToString(CultureInfo.InvariantCulture),
                    entry.MinStock.ToString(CultureInfo.InvariantCulture),
                    missing.ToString(CultureInfo.InvariantCulture),
                    unitCost.ToString("F2", CultureInfo.InvariantCulture),
                    (unitCost * missing).ToString("F2", CultureInfo.InvariantCulture));
            }));

            rows.Add(string.Empty);
            rows.Add($"{CsvField("Nota")},{CsvField("Faltante = cantidad sugerida para llegar al doble del mínimo de inventario.")}");

            await File.WriteAllLinesAsync(dialog.FileName, rows, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            MessageBox.Show(
                $"Se encontraron {lowStock.Count} producto(s) o talla(s) con bajo inventario.{Environment.NewLine}El reporte se guardó en:{Environment.NewLine}{dialog.FileName}",
                "Reporte creado",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"No se pudo crear el reporte de bajo inventario.{Environment.NewLine}{exception.Message}",
                "Error al crear reporte",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
