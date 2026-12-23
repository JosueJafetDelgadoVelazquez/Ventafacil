namespace Ventafacil.Domain.Reports;

/// <summary>Cómo se agrupan los totales del reporte de ventas.</summary>
public enum SalesReportGrouping
{
    Product,
    Category,
    Day,
    Hour
}

/// <summary>
/// Una fila del reporte: lo vendido de un producto, una categoría, un día o una hora del día.
/// <see cref="Profit"/> es la venta menos el costo de lo vendido.
/// </summary>
public sealed record SalesReportRow(
    string Name,
    string? Category,
    int Quantity,
    decimal Total,
    int SalesCount,
    decimal Share,
    decimal Cost)
{
    public decimal Profit => Total - Cost;
}

/// <summary>Resultado del reporte de ventas para un rango de fechas.</summary>
public sealed record SalesReport(
    DateTime From,
    DateTime To,
    SalesReportGrouping Grouping,
    IReadOnlyList<SalesReportRow> Rows,
    int SalesCount,
    int Quantity,
    decimal Total,
    decimal Cost,
    int ItemsWithEstimatedCost)
{
    public decimal Profit => Total - Cost;

    /// <summary>Ganancia como fracción de la venta (0 si no hubo ventas).</summary>
    public decimal Margin => Total == 0 ? 0 : Profit / Total;

    /// <summary>Importe promedio por venta (0 si no hubo ventas).</summary>
    public decimal AverageTicket => SalesCount == 0 ? 0 : Total / SalesCount;
}
