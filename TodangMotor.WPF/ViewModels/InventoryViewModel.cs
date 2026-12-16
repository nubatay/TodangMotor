using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TodangMotor.Models;
using TodangMotor.Services;

namespace TodangMotor.WPF.ViewModels
{
    public class StockLevelItem
    {
        public int ProductId { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public string Brand { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public int OnHand { get; set; }
        public int ReorderLevel { get; set; }

        public string StatusText => OnHand == 0 ? "Out of Stock" : (OnHand <= ReorderLevel ? "Low" : "OK");
        public string StatusColor => OnHand == 0 ? "#EF4444" : (OnHand <= ReorderLevel ? "#F59E0B" : "#22C55E");
    }

    public class MovementDisplayItem
    {
        public int MovementId { get; set; }
        public DateTime MovementDate { get; set; }
        public string DateDisplay => MovementDate.ToString("MMM d, yyyy · h:mm tt");
        public string ProductName { get; set; } = string.Empty;
        public string ProductBrand { get; set; } = string.Empty;
        public string MovementType { get; set; } = string.Empty;
        public int QuantityBefore { get; set; }
        public int QuantityChange { get; set; }
        public int QuantityAfter { get; set; }
        public string Notes { get; set; } = string.Empty;

        public string ChangeDisplay => QuantityChange > 0 ? $"+{QuantityChange}" : QuantityChange.ToString();
        public string ChangeColor => QuantityChange > 0 ? "#16A34A" : "#DC2626";
    }

    public partial class InventoryViewModel : ObservableObject
    {
        private readonly ProductService _productService;
        private readonly CategoryService _categoryService;
        private readonly StockMovementService _stockMovementService;

        private List<Product> _allProducts = new();
        private List<Category> _allCategories = new();

        // --- Explicit Tab Control property (avoids generator/hot-reload issues) ---
        private int _selectedTabIndex = 0;
        public int SelectedTabIndex
        {
            get => _selectedTabIndex;
            set
            {
                if (SetProperty(ref _selectedTabIndex, value))
                {
                    if (value == 1)
                        _ = LoadMovementsAsync();
                }
            }
        }

        // --- Tab 1: Stock Levels ---
        public ObservableCollection<StockLevelItem> FilteredStock { get; } = new();
        public ObservableCollection<Category> Categories { get; } = new();
        public ObservableCollection<string> StockStatusFilters { get; } = new() { "All", "OK", "Low", "Out of Stock" };

        [ObservableProperty] private string _stockSearchText = string.Empty;
        [ObservableProperty] private Category? _selectedCategory;
        [ObservableProperty] private string _selectedStockStatus = "All";
        [ObservableProperty] private bool _isLoading;

        // --- Tab 2: Movement History ---
        public ObservableCollection<MovementDisplayItem> FilteredMovements { get; } = new();
        public ObservableCollection<string> MovementTypeFilters { get; } = new() { "All", "Adjustment", "StockIn", "Sale", "Initial", "Void" };
        public ObservableCollection<string> MovementDateFilters { get; } = new() { "Today", "Last 7 Days", "Last 30 Days", "This Month", "All Time" };

        // Explicit properties for Movement History (no On...Changed partial methods needed)
        private string _movementSearchText = string.Empty;
        public string MovementSearchText
        {
            get => _movementSearchText;
            set
            {
                if (SetProperty(ref _movementSearchText, value))
                    _ = LoadMovementsAsync();
            }
        }

        private string _selectedMovementType = "All";
        public string SelectedMovementType
        {
            get => _selectedMovementType;
            set
            {
                if (SetProperty(ref _selectedMovementType, value))
                    _ = LoadMovementsAsync();
            }
        }

        private string _selectedMovementDateFilter = "Last 30 Days";
        public string SelectedMovementDateFilter
        {
            get => _selectedMovementDateFilter;
            set
            {
                if (SetProperty(ref _selectedMovementDateFilter, value))
                    _ = LoadMovementsAsync();
            }
        }

        public bool IsOwner => TodangMotor.Common.SessionManager.IsOwner;

        // Explicit command so it always exists regardless of generator state
        public IAsyncRelayCommand LoadMovementsCommand { get; }

        public event Action<Product>? RequestOpenAdjustStockDialog;

        // Optional 3rd parameter so old 2-arg calls still compile
        public InventoryViewModel(
            ProductService productService,
            CategoryService categoryService,
            StockMovementService? stockMovementService = null)
        {
            _productService = productService;
            _categoryService = categoryService;
            _stockMovementService = stockMovementService ?? new StockMovementService();

            LoadMovementsCommand = new AsyncRelayCommand(LoadMovementsAsync);

            SelectedStockStatus = "All";

            _ = LoadDataAsync();
        }

        // ============================================================
        // TAB 1: STOCK LEVELS
        // ============================================================

        [RelayCommand]
        private async Task LoadDataAsync()
        {
            IsLoading = true;
            try
            {
                var cats = await _categoryService.GetActiveCategoriesAsync();
                _allCategories = cats?.ToList() ?? new List<Category>();

                Categories.Clear();
                Categories.Add(new Category { CategoryId = 0, CategoryName = "All Categories" });
                foreach (var c in _allCategories) Categories.Add(c);

                if (SelectedCategory == null) SelectedCategory = Categories.FirstOrDefault();

                var (success, error, products) = await _productService.GetAllAsync();
                if (success)
                {
                    _allProducts = products;
                    ApplyStockFilter();
                }
            }
            catch (Exception) { }
            finally { IsLoading = false; }
        }

        partial void OnStockSearchTextChanged(string value) => ApplyStockFilter();
        partial void OnSelectedStockStatusChanged(string value) => ApplyStockFilter();
        partial void OnSelectedCategoryChanged(Category? value) => ApplyStockFilter();

        private void ApplyStockFilter()
        {
            if (_allProducts == null) return;

            var filtered = _allProducts.Where(p => p.IsActive).AsEnumerable();

            if (SelectedCategory != null && SelectedCategory.CategoryId > 0)
                filtered = filtered.Where(p => p.CategoryId == SelectedCategory.CategoryId);

            if (SelectedStockStatus == "OK") filtered = filtered.Where(p => p.QuantityOnHand > p.ReorderLevel);
            else if (SelectedStockStatus == "Low") filtered = filtered.Where(p => p.QuantityOnHand > 0 && p.QuantityOnHand <= p.ReorderLevel);
            else if (SelectedStockStatus == "Out of Stock") filtered = filtered.Where(p => p.QuantityOnHand == 0);

            if (!string.IsNullOrWhiteSpace(StockSearchText))
            {
                string search = StockSearchText.ToLower();
                filtered = filtered.Where(p =>
                    (p.ProductName?.ToLower().Contains(search) ?? false) ||
                    (p.Brand?.ToLower().Contains(search) ?? false) ||
                    (p.SKU?.ToLower().Contains(search) ?? false));
            }

            var displayList = filtered.Select(p => new StockLevelItem
            {
                ProductId = p.ProductId,
                ProductName = p.ProductName ?? string.Empty,
                Brand = p.Brand ?? string.Empty,
                CategoryName = _allCategories.FirstOrDefault(c => c.CategoryId == p.CategoryId)?.CategoryName ?? "Unknown",
                OnHand = p.QuantityOnHand,
                ReorderLevel = p.ReorderLevel
            }).OrderBy(p => p.ProductName).ToList();

            FilteredStock.Clear();
            foreach (var item in displayList) FilteredStock.Add(item);
        }

        [RelayCommand]
        private void AdjustStock(StockLevelItem item)
        {
            if (item == null) return;
            var rawProduct = _allProducts.FirstOrDefault(p => p.ProductId == item.ProductId);
            if (rawProduct != null) RequestOpenAdjustStockDialog?.Invoke(rawProduct);
        }

        // ============================================================
        // TAB 2: MOVEMENT HISTORY
        // ============================================================

        private async Task LoadMovementsAsync()
        {
            if (!IsOwner) return;

            DateTime today = DateTime.Today;
            DateTime from;
            DateTime to = today.AddDays(1);

            switch (SelectedMovementDateFilter)
            {
                case "Today":
                    from = today;
                    break;
                case "Last 7 Days":
                    from = today.AddDays(-6);
                    break;
                case "This Month":
                    from = new DateTime(today.Year, today.Month, 1);
                    break;
                case "All Time":
                    from = new DateTime(2000, 1, 1);
                    break;
                case "Last 30 Days":
                default:
                    from = today.AddDays(-29);
                    break;
            }

            try
            {
                // Use explicit result variable to avoid tuple deconstruction inference issues
                var result = await _stockMovementService.GetFilteredAsync(
                    from, to, MovementSearchText, SelectedMovementType);

                if (!result.Success) return;

                var movements = result.Movements ?? new List<StockMovement>();

                FilteredMovements.Clear();
                foreach (var m in movements)
                {
                    FilteredMovements.Add(new MovementDisplayItem
                    {
                        MovementId = m.MovementId,
                        MovementDate = m.MovementDate,
                        ProductName = m.ProductName ?? "Unknown Product",
                        ProductBrand = m.ProductBrand ?? string.Empty,
                        MovementType = m.MovementType ?? string.Empty,
                        QuantityBefore = m.QuantityBefore,
                        QuantityChange = m.QuantityChange,
                        QuantityAfter = m.QuantityAfter,
                        Notes = m.Notes ?? string.Empty
                    });
                }
            }
            catch (Exception) { }
        }
    }
}