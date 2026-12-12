using Microsoft.EntityFrameworkCore;
using Ventafacil.Domain.Abstractions;
using Ventafacil.Domain.Entities;
using Ventafacil.Infrastructure.Persistence;

namespace Ventafacil.Infrastructure.Repositories;

public class ProductRepository : IProductRepository
{
    private readonly IDbContextFactory<AppDbContext> _factory;

    public ProductRepository(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<Product>> GetAllAsync(string? search = null, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        IQueryable<Product> query = db.Products
            .AsNoTracking()
            .Include(p => p.Sizes.OrderBy(size => size.SortOrder));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(p =>
                EF.Functions.Like(p.Name, pattern) ||
                (p.Barcode != null && EF.Functions.Like(p.Barcode, pattern)) ||
                (p.Category != null && EF.Functions.Like(p.Category, pattern)) ||
                p.Sizes.Any(size => size.Barcode != null && EF.Functions.Like(size.Barcode, pattern)));
        }

        return await query.OrderBy(p => p.Name).ToListAsync(ct);
    }

    public async Task<Product?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Products
            .AsNoTracking()
            .Include(p => p.Sizes.OrderBy(size => size.SortOrder))
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task AddAsync(Product product, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await EnsureBarcodeIsUniqueAsync(db, product, ct);
        NormalizeSizes(product);

        product.CreatedAt = product.UpdatedAt = DateTime.UtcNow;
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Product product, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var current = await db.Products
                          .Include(p => p.Sizes)
                          .FirstOrDefaultAsync(p => p.Id == product.Id, ct)
                      ?? throw new InvalidOperationException("El producto ya no existe.");

        await EnsureBarcodeIsUniqueAsync(db, product, ct);
        NormalizeSizes(product);
        SyncSizes(db, current, product.Sizes);

        current.Barcode = product.Barcode;
        current.Name = product.Name;
        current.Category = product.Category;
        current.Price = product.Price;
        current.Cost = product.Cost;
        current.Stock = product.Stock;
        current.MinStock = product.MinStock;
        current.ImagePath = product.ImagePath;
        current.HasSizes = product.HasSizes;
        current.IsActive = product.IsActive;
        current.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
    }

    public async Task DeductStockAsync(IReadOnlyDictionary<Guid, int> quantities, CancellationToken ct = default)
    {
        if (quantities.Count == 0)
            throw new ArgumentException("La venta debe incluir al menos un producto.", nameof(quantities));

        if (quantities.Any(item => item.Value <= 0))
            throw new ArgumentException("La cantidad de cada producto debe ser mayor que cero.", nameof(quantities));

        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var products = await db.Products
            .Where(product => quantities.Keys.Contains(product.Id))
            .ToListAsync(ct);

        foreach (var (productId, quantity) in quantities)
        {
            var product = products.FirstOrDefault(item => item.Id == productId)
                          ?? throw new InvalidOperationException("Uno de los productos ya no está disponible.");

            if (!product.IsActive)
                throw new InvalidOperationException($"El producto {product.Name} ya no está activo.");

            if (product.HasSizes)
                throw new InvalidOperationException($"Selecciona una talla para {product.Name}.");

            if (product.Stock < quantity)
                throw new InvalidOperationException(
                    $"Existencia insuficiente para {product.Name}. Disponible: {product.Stock}; solicitado: {quantity}.");

            product.Stock -= quantity;
            product.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var current = await db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (current is null) return;

        current.IsDeleted = true;          // borrado lógico
        current.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Deja las tallas listas para guardar y calcula la existencia total.</summary>
    private static void NormalizeSizes(Product product)
    {
        if (!product.HasSizes)
        {
            product.Sizes = [];
            return;
        }

        if (product.Sizes.Count == 0)
            throw new InvalidOperationException("Agrega al menos una talla o desactiva el manejo de tallas.");

        var order = 0;
        foreach (var size in product.Sizes)
        {
            size.Name = size.Name.Trim();
            size.ProductId = product.Id;
            size.SortOrder = order++;
        }

        product.Stock = product.Sizes.Sum(size => size.Stock);
    }

    private static void SyncSizes(AppDbContext db, Product current, IReadOnlyCollection<ProductSize> sizes)
    {
        var incoming = sizes.ToDictionary(size => size.Id);

        foreach (var existing in current.Sizes.Where(size => !incoming.ContainsKey(size.Id)).ToList())
        {
            current.Sizes.Remove(existing);
            db.ProductSizes.Remove(existing);
        }

        foreach (var size in sizes)
        {
            var existing = current.Sizes.FirstOrDefault(item => item.Id == size.Id);
            if (existing is null)
            {
                // Se agrega explícitamente para que EF lo trate como nuevo (la clave ya viene asignada).
                db.ProductSizes.Add(size);
                continue;
            }

            existing.Name = size.Name;
            existing.Barcode = size.Barcode;
            existing.Price = size.Price;
            existing.Cost = size.Cost;
            existing.Stock = size.Stock;
            existing.MinStock = size.MinStock;
            existing.SortOrder = size.SortOrder;
        }
    }

    private static async Task EnsureBarcodeIsUniqueAsync(AppDbContext db, Product product, CancellationToken ct)
    {
        var barcodes = product.Sizes
            .Where(size => product.HasSizes && !string.IsNullOrWhiteSpace(size.Barcode))
            .Select(size => size.Barcode!.Trim())
            .Prepend(product.Barcode?.Trim())
            .Where(barcode => !string.IsNullOrWhiteSpace(barcode))
            .Cast<string>()
            .ToList();

        var repeated = barcodes
            .GroupBy(barcode => barcode, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (repeated is not null)
            throw new InvalidOperationException($"El código de barras {repeated.Key} está repetido en este producto.");

        foreach (var barcode in barcodes)
        {
            var usedByProduct = await db.Products.AnyAsync(
                p => p.Barcode == barcode && p.Id != product.Id, ct);
            var usedBySize = await db.ProductSizes.AnyAsync(
                size => size.Barcode == barcode && size.ProductId != product.Id &&
                        db.Products.Any(p => p.Id == size.ProductId && p.HasSizes), ct);

            if (usedByProduct || usedBySize)
                throw new InvalidOperationException($"Ya existe un producto con el código de barras {barcode}.");
        }
    }
}
