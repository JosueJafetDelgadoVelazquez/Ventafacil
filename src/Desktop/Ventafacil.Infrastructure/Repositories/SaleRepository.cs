using Microsoft.EntityFrameworkCore;
using Ventafacil.Domain.Abstractions;
using Ventafacil.Domain.Entities;
using Ventafacil.Domain.Reports;
using Ventafacil.Infrastructure.Persistence;

namespace Ventafacil.Infrastructure.Repositories;

public class SaleRepository : ISaleRepository
{
    private readonly IDbContextFactory<AppDbContext> _factory;

    public SaleRepository(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<Sale>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Sales
            .AsNoTracking()
            .Include(sale => sale.Items)
            .OrderByDescending(sale => sale.SoldAt)
            .ToListAsync(ct);
    }

    public async Task<SalesReport> GetSalesReportAsync(
        DateTime from,
        DateTime to,
        SalesReportGrouping grouping,
        CancellationToken ct = default)
    {
        var start = from.Date;
        var end = to.Date;
        if (end < start)
            (start, end) = (end, start);
        var endExclusive = end.AddDays(1);

        await using var db = await _factory.CreateDbContextAsync(ct);

        // Los montos se guardan en centavos, así que la suma se hace en memoria.
        var lines = await db.SaleItems
            .AsNoTracking()
            .Join(db.Sales.Where(sale => sale.SoldAt >= start && sale.SoldAt < endExclusive),
                item => item.SaleId,
                sale => sale.Id,
                (item, sale) => new
                {
                    item.SaleId,
                    item.ProductId,
                    item.ProductName,
                    item.SizeName,
                    item.UnitPrice,
                    item.Quantity
                })
            .ToListAsync(ct);

        // Se incluyen productos eliminados para que sus ventas sigan apareciendo con su nombre y categoría.
        var productIds = lines.Select(line => line.ProductId).Distinct().ToList();
        var products = await db.Products
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(product => productIds.Contains(product.Id))
            .Select(product => new { product.Id, product.Name, product.Category })
            .ToDictionaryAsync(product => product.Id, ct);

        const string noCategory = "Sin categoría";
        var enriched = lines.Select(line =>
        {
            products.TryGetValue(line.ProductId, out var product);
            var category = string.IsNullOrWhiteSpace(product?.Category) ? noCategory : product!.Category!.Trim();
            var name = product?.Name ?? StripSize(line.ProductName, line.SizeName);
            return new
            {
                line.SaleId,
                line.ProductId,
                Name = name,
                Category = category,
                line.Quantity,
                Total = line.UnitPrice * line.Quantity
            };
        }).ToList();

        var grandTotal = enriched.Sum(line => line.Total);

        IEnumerable<SalesReportRow> rows = grouping == SalesReportGrouping.Category
            ? enriched
                .GroupBy(line => line.Category, StringComparer.CurrentCultureIgnoreCase)
                .Select(group => new SalesReportRow(
                    group.First().Category,
                    null,
                    group.Sum(line => line.Quantity),
                    group.Sum(line => line.Total),
                    group.Select(line => line.SaleId).Distinct().Count(),
                    Share(group.Sum(line => line.Total), grandTotal)))
            : enriched
                .GroupBy(line => line.ProductId)
                .Select(group => new SalesReportRow(
                    group.First().Name,
                    group.First().Category,
                    group.Sum(line => line.Quantity),
                    group.Sum(line => line.Total),
                    group.Select(line => line.SaleId).Distinct().Count(),
                    Share(group.Sum(line => line.Total), grandTotal)));

        return new SalesReport(
            start,
            end,
            grouping,
            rows.OrderByDescending(row => row.Total).ThenBy(row => row.Name).ToList(),
            enriched.Select(line => line.SaleId).Distinct().Count(),
            enriched.Sum(line => line.Quantity),
            grandTotal);
    }

    private static decimal Share(decimal value, decimal total) =>
        total == 0 ? 0 : value / total;

    private static string StripSize(string productName, string? sizeName)
    {
        var suffix = $" - Talla {sizeName}";
        return sizeName is not null && productName.EndsWith(suffix, StringComparison.Ordinal)
            ? productName[..^suffix.Length]
            : productName;
    }

    public async Task CompleteSaleAsync(Sale sale, CancellationToken ct = default)
    {
        if (sale.Items.Count == 0)
            throw new ArgumentException("La venta debe incluir al menos un producto.", nameof(sale));

        if (sale.Items.Any(item => item.Quantity <= 0))
            throw new ArgumentException("La cantidad de cada producto debe ser mayor que cero.", nameof(sale));

        sale.Total = sale.Items.Sum(item => item.LineTotal);
        sale.SoldAt = DateTime.Now;

        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var productIds = sale.Items.Select(item => item.ProductId).Distinct().ToList();
        var products = await db.Products
            .Include(product => product.Sizes)
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, ct);

        foreach (var item in sale.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
                throw new InvalidOperationException("Uno de los productos ya no está disponible.");

            if (!product.IsActive)
                throw new InvalidOperationException($"El producto {product.Name} ya no está activo.");

            if (product.HasSizes)
            {
                if (item.ProductSizeId is not { } sizeId)
                    throw new InvalidOperationException($"Selecciona una talla para {product.Name}.");

                var size = product.Sizes.FirstOrDefault(candidate => candidate.Id == sizeId)
                           ?? throw new InvalidOperationException(
                               $"La talla {item.SizeName} de {product.Name} ya no está disponible.");

                if (size.Stock < item.Quantity)
                    throw new InvalidOperationException(
                        $"Existencia insuficiente para {product.Name} talla {size.Name}. Disponible: {size.Stock}; solicitado: {item.Quantity}.");

                size.Stock -= item.Quantity;
                product.Stock = product.Sizes.Sum(candidate => candidate.Stock);
            }
            else
            {
                if (product.Stock < item.Quantity)
                    throw new InvalidOperationException(
                        $"Existencia insuficiente para {product.Name}. Disponible: {product.Stock}; solicitado: {item.Quantity}.");

                product.Stock -= item.Quantity;
            }

            product.UpdatedAt = DateTime.UtcNow;
        }

        db.Sales.Add(sale);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
