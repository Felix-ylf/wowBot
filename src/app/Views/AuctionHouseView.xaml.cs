using System.Windows.Controls;
using cn.felix.wowBot.Client.ViewModels;

namespace cn.felix.wowBot.Client.Views;

public partial class AuctionHouseView : UserControl
{
    public AuctionHouseView() => InitializeComponent();

    private async void OnListingsScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is ScrollViewer viewer && viewer.ScrollableHeight - viewer.VerticalOffset < 3
            && (e.VerticalChange > 0 || e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
            && DataContext is AuctionHouseViewModel vm)
            await vm.LoadMoreAsync(automatic: true);
    }

    private async void BatchDropDownOpened(object sender, EventArgs e)
    {
        if (sender is ComboBox { DataContext: AuctionHouseViewModel viewModel })
            await viewModel.RefreshBatchesAsync();
    }
}
