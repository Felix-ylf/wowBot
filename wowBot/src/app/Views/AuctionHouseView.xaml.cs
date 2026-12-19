using System.Windows.Controls;
using cn.felix.wowBot.Client.ViewModels;

namespace cn.felix.wowBot.Client.Views;

public partial class AuctionHouseView : UserControl
{
    public AuctionHouseView() => InitializeComponent();

    private async void BatchDropDownOpened(object sender, EventArgs e)
    {
        if (sender is ComboBox { DataContext: AuctionHouseViewModel viewModel })
            await viewModel.RefreshBatchesAsync();
    }
}
