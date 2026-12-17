using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using Ventafacil.Domain.Reports;

namespace Ventafacil.Desktop;

// Reporte de ventas: totales por producto o por categoría en un rango de fechas configurable.
public partial class MainWindow
{
    private static readonly CultureInfo MoneyCulture = CultureInfo.GetCultureInfo("es-MX");
    private SalesReport? _currentSalesReport;

    private SalesReportGrouping SelectedReportGrouping =>
        ReportByCategoryToggle.IsChecked == true
            ? SalesReportGrouping.Category
            : SalesReportGrouping.Product;

    private async void Reports_Click(object sender, RoutedEventArgs e)
    {
        ShowContent(ReportsContentView, ReportsButton);

        // La primera vez se propone el mes en curso.
        if (ReportFromDatePicker.SelectedDate is null || ReportToDatePicker.SelectedDate is null)
            SetReportRange(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), DateTime.Today);

        await GenerateSalesReportAsync();
    }

    private async void ReportGrouping_Click(object sender, RoutedEventArgs e)
    {
        var byCategory = sender == ReportByCategoryToggle;
        ReportByCategoryToggle.IsChecked = byCategory;
        ReportByProductToggle.IsChecked = !byCategory;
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
            var report = await _salesRepository.GetSalesReportAsync(from, to, SelectedReportGrouping);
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

        var byCategory = report.Grouping == SalesReportGrouping.Category;
        ReportRowsTitle.Text = byCategory ? "Totales por categoría" : "Totales por producto";
        ReportNameHeader.Text = byCategory ? "CATEGORÍA" : "PRODUCTO";

        ReportRowsList.ItemsSource = report.Rows;
        ReportTotalText.Text = report.Total.ToString("C2", MoneyCulture);
        ReportSalesCountText.Text = report.SalesCount.ToString("N0", MoneyCulture);
        ReportQuantityText.Text = report.Quantity.ToString("N0", MoneyCulture);
        ReportEmptyText.Visibility = report.Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ExportSalesReportButton.IsEnabled = report.Rows.Count > 0;
    }

    private async void ExportSalesReport_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSalesReport is not { } report)
            return;

        var byCategory = report.Grouping == SalesReportGrouping.Category;
        var dialog = new SaveFileDialog
        {
            Title = "Guardar reporte de ventas",
            FileName = $"ventas-{(byCategory ? "categoria" : "producto")}-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.csv",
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
                byCategory
                    ? "Categoría,Ventas,Cantidad,Porcentaje,Total"
                    : "Producto,Categoría,Ventas,Cantidad,Porcentaje,Total"
            };

            rows.AddRange(report.Rows.Select(row =>
            {
                var values = new List<string> { CsvField(row.Name) };
                if (!byCategory)
                    values.Add(CsvField(row.Category));
                values.Add(row.SalesCount.ToString(CultureInfo.InvariantCulture));
                values.Add(row.Quantity.ToString(CultureInfo.InvariantCulture));
                values.Add((row.Share * 100m).ToString("F2", CultureInfo.InvariantCulture));
                values.Add(row.Total.ToString("F2", CultureInfo.InvariantCulture));
                return string.Join(",", values);
            }));

            var totalRow = new List<string> { CsvField("Total") };
            if (!byCategory)
                totalRow.Add(CsvField(null));
            totalRow.Add(report.SalesCount.ToString(CultureInfo.InvariantCulture));
            totalRow.Add(report.Quantity.ToString(CultureInfo.InvariantCulture));
            totalRow.Add(report.Total == 0 ? "0.00" : "100.00");
            totalRow.Add(report.Total.ToString("F2", CultureInfo.InvariantCulture));
            rows.Add(string.Join(",", totalRow));

            rows.Add(string.Empty);
            rows.Add($"{CsvField("Periodo")},{CsvField($"{report.From:dd/MM/yyyy} - {report.To:dd/MM/yyyy}")}");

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
}
