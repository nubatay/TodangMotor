using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using TodangMotor.Services;
using TodangMotor.WPF.ViewModels;

namespace TodangMotor.WPF.Views
{
    public partial class InventoryView : UserControl
    {
        public InventoryView()
        {
            InitializeComponent();

            var productService = App.ServiceProvider.GetRequiredService<ProductService>();
            var categoryService = App.ServiceProvider.GetRequiredService<CategoryService>();
            var stockMovementService = App.ServiceProvider.GetRequiredService<StockMovementService>();

            var vm = new InventoryViewModel(productService, categoryService, stockMovementService);
            DataContext = vm;

            vm.RequestOpenAdjustStockDialog += (product) =>
            {
                var dialog = new AdjustStockDialog(product);
                dialog.Owner = Window.GetWindow(this);

                if (dialog.ShowDialog() == true)
                {
                    vm.LoadDataCommand.Execute(null);
                    vm.LoadMovementsCommand.Execute(null);
                }
            };
        }
    }
}