using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Ventafacil.Domain.Entities;

namespace Ventafacil.Desktop;

public partial class ProductEditorWindow : Window
{
    private readonly Product? _productBeingEdited;
    private string? _selectedImagePath;
    private bool _removeImage;
    private readonly ObservableCollection<SizeRow> _sizes = [];

    private const string ClothingCategory = "Ropa";

    // Evita actualizar la UI mientras InitializeComponent aún crea los controles.
    private bool _isInitialized;

    public Product? SavedProduct { get; private set; }

    public ProductEditorWindow()
    {
        InitializeComponent();
        _isInitialized = true;
        SizesGrid.ItemsSource = _sizes;
        _sizes.CollectionChanged += (_, _) => UpdateSizesUi();
        UpdateSizesUi();
        NameTextBox.Focus();
    }

    public ProductEditorWindow(Product product) : this()
    {
        _productBeingEdited = product;
        Title = "Editar producto";
        EditorTitleText.Text = "Editar producto";
        EditorDescriptionText.Text = "Actualiza los datos del producto en el inventario";
        SaveProductButton.Content = "Guardar cambios";

        NameTextBox.Text = product.Name;
        BarcodeTextBox.Text = product.Barcode ?? string.Empty;
        CategoryComboBox.Text = product.Category ?? string.Empty;
        PriceTextBox.Text = product.Price.ToString(CultureInfo.CurrentCulture);
        CostTextBox.Text = product.Cost.ToString(CultureInfo.CurrentCulture);
        StockTextBox.Text = product.Stock.ToString(CultureInfo.CurrentCulture);
        MinStockTextBox.Text = product.MinStock.ToString(CultureInfo.CurrentCulture);
        LoadSizes(product);

        if (!string.IsNullOrWhiteSpace(product.ImagePath))
        {
            var bitmap = new ImagePathToBitmapConverter().Convert(
                product.ImagePath,
                typeof(BitmapSource),
                null,
                CultureInfo.CurrentCulture) as BitmapSource;
            if (bitmap is not null)
            {
                ProductImagePreview.Source = bitmap;
                ProductImagePreview.Visibility = Visibility.Visible;
                NoImageText.Visibility = Visibility.Collapsed;
            }

            RemoveImageButton.Visibility = Visibility.Visible;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowValidationError("Escribe el nombre del producto.", NameTextBox);
            return;
        }

        var category = CategoryComboBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(category))
        {
            ShowValidationError("Selecciona una categoría para el producto.", CategoryComboBox);
            return;
        }

        var hasSizes = IsClothing(category) && UseSizesCheckBox.IsChecked == true;
        var sharePrice = !hasSizes || SharePriceCheckBox.IsChecked == true;
        var shareCost = !hasSizes || ShareCostCheckBox.IsChecked == true;
        var shareMinStock = !hasSizes || ShareMinStockCheckBox.IsChecked == true;
        var shareBarcode = !hasSizes || ShareBarcodeCheckBox.IsChecked == true;

        decimal price = 0, cost = 0;
        int stock = 0, minStock = 0;

        if (sharePrice && !TryParseNonNegativeDecimal(PriceTextBox.Text, out price))
        {
            ShowValidationError("Escribe un precio válido y no negativo.", PriceTextBox);
            return;
        }

        if (shareCost && !TryParseNonNegativeDecimal(CostTextBox.Text, out cost))
        {
            ShowValidationError("Escribe un costo válido y no negativo.", CostTextBox);
            return;
        }

        if (!hasSizes && !TryParseNonNegativeInt(StockTextBox.Text, out stock))
        {
            ShowValidationError("La existencia debe ser un número entero no negativo.", StockTextBox);
            return;
        }

        if (shareMinStock && !TryParseNonNegativeInt(MinStockTextBox.Text, out minStock))
        {
            ShowValidationError("El mínimo de inventario debe ser un número entero no negativo.", MinStockTextBox);
            return;
        }

        var productId = _productBeingEdited?.Id ?? Guid.NewGuid();
        var sizes = new List<ProductSize>();
        if (hasSizes)
        {
            if (_sizes.Count == 0)
            {
                ShowValidationError("Agrega al menos una talla o desmarca «Manejar tallas».", CustomSizeTextBox);
                return;
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in _sizes)
            {
                var sizeName = row.Name.Trim();
                if (sizeName.Length == 0)
                {
                    ShowValidationError("Todas las tallas deben tener nombre.", SizesGrid);
                    return;
                }

                if (!names.Add(sizeName))
                {
                    ShowValidationError($"La talla {sizeName} está repetida.", SizesGrid);
                    return;
                }

                decimal sizePrice = 0, sizeCost = 0;
                int sizeMinStock = 0;
                if (!sharePrice && !TryParseNonNegativeDecimal(row.Price, out sizePrice))
                {
                    ShowValidationError($"Escribe un precio válido para la talla {sizeName}.", SizesGrid);
                    return;
                }

                if (!shareCost && !TryParseNonNegativeDecimal(row.Cost, out sizeCost))
                {
                    ShowValidationError($"Escribe un costo válido para la talla {sizeName}.", SizesGrid);
                    return;
                }

                if (!TryParseNonNegativeInt(row.Stock, out var sizeStock))
                {
                    ShowValidationError($"La existencia de la talla {sizeName} debe ser un número entero no negativo.", SizesGrid);
                    return;
                }

                if (!shareMinStock && !TryParseNonNegativeInt(row.MinStock, out sizeMinStock))
                {
                    ShowValidationError($"El mínimo de la talla {sizeName} debe ser un número entero no negativo.", SizesGrid);
                    return;
                }

                sizes.Add(new ProductSize
                {
                    Id = row.Id,
                    ProductId = productId,
                    Name = sizeName,
                    Barcode = shareBarcode ? null : EmptyToNull(row.Barcode),
                    Price = sharePrice ? null : sizePrice,
                    Cost = shareCost ? null : sizeCost,
                    Stock = sizeStock,
                    MinStock = shareMinStock ? null : sizeMinStock
                });
            }

            // Valores generales para listados cuando cada talla tiene su propio dato.
            stock = sizes.Sum(size => size.Stock);
            if (!sharePrice) price = sizes.Min(size => size.Price!.Value);
            if (!shareCost) cost = sizes.Min(size => size.Cost!.Value);
        }

        try
        {
            SavedProduct = new Product
            {
                Id = productId,
                Name = name,
                Barcode = EmptyToNull(BarcodeTextBox.Text),
                Category = category,
                Price = price,
                Cost = cost,
                Stock = stock,
                MinStock = minStock,
                ImagePath = GetImagePath(),
                HasSizes = hasSizes,
                Sizes = sizes,
                IsActive = _productBeingEdited?.IsActive ?? true,
                IsDeleted = _productBeingEdited?.IsDeleted ?? false,
                CreatedAt = _productBeingEdited?.CreatedAt ?? DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowValidationError($"No se pudo guardar la imagen.{Environment.NewLine}{exception.Message}", NameTextBox);
            return;
        }
        DialogResult = true;
    }

    private void LoadSizes(Product product)
    {
        if (!product.HasSizes || product.Sizes.Count == 0)
            return;

        var ordered = product.Sizes.OrderBy(size => size.SortOrder).ToList();
        SharePriceCheckBox.IsChecked = ordered.All(size => size.Price is null);
        ShareCostCheckBox.IsChecked = ordered.All(size => size.Cost is null);
        ShareMinStockCheckBox.IsChecked = ordered.All(size => size.MinStock is null);
        ShareBarcodeCheckBox.IsChecked = ordered.All(size => string.IsNullOrWhiteSpace(size.Barcode));

        foreach (var size in ordered)
        {
            _sizes.Add(new SizeRow
            {
                Id = size.Id,
                Name = size.Name,
                Barcode = size.Barcode ?? string.Empty,
                Price = product.GetPrice(size).ToString(CultureInfo.CurrentCulture),
                Cost = product.GetCost(size).ToString(CultureInfo.CurrentCulture),
                Stock = size.Stock.ToString(CultureInfo.CurrentCulture),
                MinStock = product.GetMinStock(size).ToString(CultureInfo.CurrentCulture)
            });
        }

        UseSizesCheckBox.IsChecked = true;
        UpdateSizesUi();
    }

    private void CategoryComboBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateSizesUi();

    private void CategoryComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Al elegir de la lista, el texto se actualiza después de este evento.
        Dispatcher.BeginInvoke(UpdateSizesUi);
    }

    private void SizesOption_Changed(object sender, RoutedEventArgs e) => UpdateSizesUi();

    private void AddPresetSizes_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string sizes })
            AddSizes(sizes);
    }

    private void AddCustomSize_Click(object sender, RoutedEventArgs e)
    {
        AddSizes(CustomSizeTextBox.Text);
        CustomSizeTextBox.Clear();
        CustomSizeTextBox.Focus();
    }

    private void CustomSizeTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        AddCustomSize_Click(sender, e);
    }

    private void RemoveSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SizeRow row })
            _sizes.Remove(row);
    }

    private void AddSizes(string commaSeparatedSizes)
    {
        // Las tallas nuevas toman como sugerencia los valores generales capturados.
        var defaultPrice = PriceTextBox.Text.Trim();
        var defaultCost = CostTextBox.Text.Trim();
        var defaultMinStock = MinStockTextBox.Text.Trim();

        foreach (var name in commaSeparatedSizes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (_sizes.Any(row => string.Equals(row.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
                continue;

            _sizes.Add(new SizeRow
            {
                Name = name,
                Price = defaultPrice,
                Cost = defaultCost,
                Stock = "0",
                MinStock = defaultMinStock
            });
        }

        ValidationText.Text = string.Empty;
    }

    private void UpdateSizesUi()
    {
        // Las casillas con IsChecked="True" disparan Checked durante InitializeComponent,
        // antes de que existan los controles definidos más abajo en el XAML.
        if (!_isInitialized)
            return;

        var isClothing = IsClothing(CategoryComboBox.Text);
        var hasSizes = isClothing && UseSizesCheckBox.IsChecked == true;

        SizesSection.Visibility = isClothing ? Visibility.Visible : Visibility.Collapsed;
        SizesConfigPanel.Visibility = hasSizes ? Visibility.Visible : Visibility.Collapsed;
        SizesEmptyText.Visibility = _sizes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SizesGrid.Visibility = _sizes.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        var sharePrice = SharePriceCheckBox.IsChecked == true;
        var shareCost = ShareCostCheckBox.IsChecked == true;
        var shareMinStock = ShareMinStockCheckBox.IsChecked == true;
        var shareBarcode = ShareBarcodeCheckBox.IsChecked == true;

        SizePriceColumn.Visibility = sharePrice ? Visibility.Collapsed : Visibility.Visible;
        SizeCostColumn.Visibility = shareCost ? Visibility.Collapsed : Visibility.Visible;
        SizeMinStockColumn.Visibility = shareMinStock ? Visibility.Collapsed : Visibility.Visible;
        SizeBarcodeColumn.Visibility = shareBarcode ? Visibility.Collapsed : Visibility.Visible;

        PricePanel.Visibility = !hasSizes || sharePrice ? Visibility.Visible : Visibility.Collapsed;
        CostPanel.Visibility = !hasSizes || shareCost ? Visibility.Visible : Visibility.Collapsed;
        StockPanel.Visibility = hasSizes ? Visibility.Collapsed : Visibility.Visible;
        MinStockPanel.Visibility = !hasSizes || shareMinStock ? Visibility.Visible : Visibility.Collapsed;
        MinStockLabel.Text = hasSizes ? "Mínimo por talla *" : "Mínimo de inventario *";
    }

    private static bool IsClothing(string? category) =>
        string.Equals(category?.Trim(), ClothingCategory, StringComparison.OrdinalIgnoreCase);

    private void SelectImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Seleccionar imagen del producto",
            Filter = "Imágenes (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp",
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(dialog.FileName);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();

            _selectedImagePath = dialog.FileName;
            _removeImage = false;
            ProductImagePreview.Source = bitmap;
            ProductImagePreview.Visibility = Visibility.Visible;
            NoImageText.Visibility = Visibility.Collapsed;
            RemoveImageButton.Visibility = Visibility.Visible;
        }
        catch (Exception)
        {
            ShowValidationError("La imagen seleccionada no es válida.", NameTextBox);
        }
    }

    private void RemoveImage_Click(object sender, RoutedEventArgs e)
    {
        _selectedImagePath = null;
        _removeImage = true;
        ProductImagePreview.Source = null;
        ProductImagePreview.Visibility = Visibility.Collapsed;
        NoImageText.Visibility = Visibility.Visible;
        RemoveImageButton.Visibility = Visibility.Collapsed;
    }

    private string? GetImagePath()
    {
        if (_removeImage)
            return null;

        return _selectedImagePath is null
            ? _productBeingEdited?.ImagePath
            : CopySelectedImage();
    }

    private string? CopySelectedImage()
    {
        if (string.IsNullOrWhiteSpace(_selectedImagePath))
            return null;

        var imagesFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Ventafacil",
            "Images");
        Directory.CreateDirectory(imagesFolder);

        var extension = Path.GetExtension(_selectedImagePath).ToLowerInvariant();
        var destination = Path.Combine(imagesFolder, $"{Guid.NewGuid():N}{extension}");
        File.Copy(_selectedImagePath, destination);
        return destination;
    }

    private static bool TryParseNonNegativeDecimal(string text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value) && value >= 0;

    private static bool TryParseNonNegativeInt(string text, out int value) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out value) && value >= 0;

    private static string? EmptyToNull(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private void ShowValidationError(string message, Control control)
    {
        ValidationText.Text = message;
        control.Focus();
    }

    /// <summary>Fila editable de la tabla de tallas (texto libre; se valida al guardar).</summary>
    public sealed class SizeRow
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public string Barcode { get; set; } = string.Empty;
        public string Price { get; set; } = string.Empty;
        public string Cost { get; set; } = string.Empty;
        public string Stock { get; set; } = "0";
        public string MinStock { get; set; } = string.Empty;
    }
}
