namespace Ventafacil.Domain.Entities;

public class Product
{
    // Guid: permite crear productos sin conexión y sincronizarlos después sin choques de ID.
    public Guid Id { get; set; } = Guid.NewGuid();

    public string? Barcode { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Category { get; set; }

    public decimal Price { get; set; }   // precio de venta
    public decimal Cost { get; set; }    // costo de compra
    public int Stock { get; set; }
    public int MinStock { get; set; }    // alerta de stock bajo
    public string? ImagePath { get; set; }

    // Tallas (opcional, pensado para la categoría Ropa). Si HasSizes es true,
    // Stock es la suma de las existencias de cada talla.
    public bool HasSizes { get; set; }
    public List<ProductSize> Sizes { get; set; } = [];

    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }  // borrado lógico (útil para respaldos/sync)

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public bool IsLowStock => HasSizes && Sizes.Count > 0
        ? Sizes.Any(size => size.Stock <= GetMinStock(size))
        : Stock <= MinStock;

    public string? SizesSummary => HasSizes && Sizes.Count > 0
        ? "Tallas: " + string.Join(" · ", Sizes.OrderBy(size => size.SortOrder).Select(size => $"{size.Name} ({size.Stock})"))
        : null;

    public decimal GetPrice(ProductSize? size) => size?.Price ?? Price;
    public decimal GetCost(ProductSize? size) => size?.Cost ?? Cost;
    public int GetMinStock(ProductSize? size) => size?.MinStock ?? MinStock;
}

