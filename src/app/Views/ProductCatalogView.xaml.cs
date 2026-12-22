using System.Windows.Controls;
using cn.felix.wowBot.Client.ViewModels;
namespace cn.felix.wowBot.Client.Views;
public partial class ProductCatalogView : UserControl
{
    private async void OnCategorySelected(object sender, System.Windows.RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is ProductCatalogViewModel vm && e.NewValue is ProductGroupNode node)
            await vm.SelectCategoryAsync(node);
    }
    private async void OnProductsScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is ScrollViewer viewer && viewer.ScrollableHeight - viewer.VerticalOffset < 3
            && (e.VerticalChange > 0 || e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
            && DataContext is ProductCatalogViewModel vm)
            await vm.LoadMoreAsync(automatic: true);
    }
    public ProductCatalogView() => InitializeComponent();
}
