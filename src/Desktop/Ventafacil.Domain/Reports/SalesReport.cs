namespace Ventafacil.Domain.Reports;

/// <summary>Cómo se agrupan los totales del reporte de ventas.</summary>
public enum SalesReportGrouping
{
    Product,
    Category
}

/// <summary>Una fila del reporte: el total vendido de un producto o de una categoría.</summary>
public sealed record SalesReportRow(
    string Name,
    string? Category,
    int Quantity,
    decimal Total,
    int SalesCount,
    decimal Share);

/// <summary>Resultado del reporte de ventas para un rango de fechas.</summary>
public sealed record SalesReport(
    DateTime From,
    DateTime To,
    SalesReportGrouping Grouping,
    IReadOnlyList<SalesReportRow> Rows,
    int SalesCount,
    int Quantity,
    decimal Total);
