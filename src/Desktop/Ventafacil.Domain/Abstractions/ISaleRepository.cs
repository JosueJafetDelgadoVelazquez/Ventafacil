using Ventafacil.Domain.Entities;
using Ventafacil.Domain.Reports;

namespace Ventafacil.Domain.Abstractions;

public interface ISaleRepository
{
    Task<IReadOnlyList<Sale>> GetAllAsync(CancellationToken ct = default);
    Task CompleteSaleAsync(Sale sale, CancellationToken ct = default);

    /// <summary>
    /// Totales de venta entre <paramref name="from"/> y <paramref name="to"/> (ambos días incluidos),
    /// agrupados por producto o por categoría.
    /// </summary>
    Task<SalesReport> GetSalesReportAsync(
        DateTime from,
        DateTime to,
        SalesReportGrouping grouping,
        CancellationToken ct = default);
}
