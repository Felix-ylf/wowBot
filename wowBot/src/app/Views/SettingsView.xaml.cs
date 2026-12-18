using System.Windows.Controls;
namespace cn.felix.wowBot.Client.Views;
public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();
    public void FocusLanguage() => ChineseOption.Focus();
}
