using System.Windows.Controls;
namespace WowBot.Views;
public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();
    public void FocusLanguage() => ChineseOption.Focus();
}
