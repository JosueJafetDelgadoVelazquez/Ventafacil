using System.Windows;
using Ventafacil.Domain.Entities;

namespace Ventafacil.Desktop;

public partial class SizePickerWindow : Window
{
    public ProductSize? SelectedSize { get; private set; }

    public SizePickerWindow(Product product, Func<ProductSize, int> quantityInCart)
    {
        InitializeComponent();
        ProductNameText.Text = product.Name;
        SizesList.ItemsSource = product.Sizes
            .OrderBy(size => size.SortOrder)
            .Select(size =>
            {
                var available = size.Stock - quantityInCart(size);
                return new SizeOption(size, size.Name, product.GetPrice(size), available, available > 0);
            })
            .ToList();
    }

    private void Size_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: SizeOption option })
            return;

        SelectedSize = option.Size;
        DialogResult = true;
    }

    public sealed record SizeOption(ProductSize Size, string Name, decimal Price, int Stock, bool IsAvailable);
}
