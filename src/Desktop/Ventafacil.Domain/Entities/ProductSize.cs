namespace Ventafacil.Domain.Entities;

/// <summary>
/// Talla de un producto (por ejemplo, ropa). Cada talla lleva su propia existencia.
/// Precio, costo y mínimo de inventario son opcionales: si valen null se comparten
/// y se toma el valor general del producto.
/// </summary>
public class ProductSize
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Barcode { get; set; }

    public decimal? Price { get; set; }   // null = usa el precio del producto
    public decimal? Cost { get; set; }    // null = usa el costo del producto
    public int Stock { get; set; }
    public int? MinStock { get; set; }    // null = usa el mínimo del producto

    public int SortOrder { get; set; }
}
