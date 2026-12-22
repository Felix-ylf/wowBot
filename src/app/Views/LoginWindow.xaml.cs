using System.Windows;
using cn.felix.wowBot.Client.Services;

namespace cn.felix.wowBot.Client.Views;

public partial class LoginWindow : Window
{
    private readonly AuthenticationClient _auth;
    private readonly string _baseUrl;
    public string? UserName { get; private set; }

    public LoginWindow(AuthenticationClient auth, string baseUrl)
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        _auth = auth;
        _baseUrl = baseUrl;
        ServerText.Text = Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
            ? $"服务器：{uri.Host}{(uri.IsDefaultPort ? "" : $":{uri.Port}")}" : "请先在设定中填写服务器 API 地址";
        Loaded += (_, _) => CodeInput.Focus();
    }

    private async void LoginClick(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        if (LoginButton.IsEnabled == false) return;
        if (string.IsNullOrWhiteSpace(CodeInput.Text) || string.IsNullOrEmpty(PasswordInput.Password))
        {
            ShowError("请输入账号和密码。");
            return;
        }
        try
        {
            LoginButton.IsEnabled = false;
            LoginProgress.Visibility = Visibility.Visible;
            UserName = await _auth.LoginAsync(_baseUrl, CodeInput.Text.Trim(), PasswordInput.Password);
            DialogResult = true;
        }
        catch (Exception ex) { ShowError(ex.Message); }
        finally
        {
            LoginButton.IsEnabled = true;
            LoginProgress.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.UpdateLayout();
        ErrorText.BringIntoView();
    }
}
