namespace Ventafacil.Domain.Entities;

public class SaleItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SaleId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public Guid? ProductSizeId { get; set; }
    public string? SizeName { get; set; }
    public decimal UnitPrice { get; set; }

    // Costo unitario al momento de la venta, para calcular la ganancia. Es null en
    // ventas registradas antes de guardar este dato.
    public decimal? UnitCost { get; set; }
    public int Quantity { get; set; }

    public decimal LineTotal => UnitPrice * Quantity;
}
