using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using Prism.DryIoc;
using Prism.Ioc;
using Prism.Modularity;
using cn.felix.wowBot.client.Modules;
using cn.felix.wowBot.client.Logging;
using cn.felix.wowBot.client.Services;

namespace cn.felix.wowBot.client;

public partial class App : PrismApplication
{
    private BotSession? _session;
    private AppLogging? _logging;
    private ILogger<App>? _logger;

    protected override void OnStartup(StartupEventArgs e)
    {
        _logging = new AppLogging(AppPaths.LogDirectory);
        _logger = _logging.Factory.CreateLogger<App>();
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        try
        {
            _logger.LogInformation("wowBot 启动，版本 {Version}", typeof(App).Assembly.GetName().Version);
            base.OnStartup(e);
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "应用启动失败");
            _logging.Dispose();
            throw;
        }
    }

    protected override void RegisterTypes(IContainerRegistry containerRegistry)
    {
        Bootstrapper.RegisterServices(containerRegistry, Dispatcher, _logging!);
    }

    protected override void ConfigureModuleCatalog(IModuleCatalog moduleCatalog)
    {
        moduleCatalog.AddModule<FishingModule>();
    }

    protected override Window CreateShell() => Container.Resolve<MainWindow>();

    protected override void OnInitialized()
    {
        _session = Container.Resolve<BotSession>();
        _session.Initialize();
        base.OnInitialized();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _session?.Dispose();
            _logger?.LogInformation("wowBot 退出，退出码 {ExitCode}", e.ApplicationExitCode);
            base.OnExit(e);
        }
        catch (Exception ex)
        {
            _logger?.LogCritical(ex, "应用退出清理失败");
            throw;
        }
        finally
        {
            DispatcherUnhandledException -= OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
            _logging?.Dispose();
        }
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        try
        {
            _logger?.LogCritical(e.ExceptionObject as Exception,
                "未处理的线程异常，进程即将终止：{IsTerminating}", e.IsTerminating);
        }
        finally
        {
            if (e.IsTerminating) _logging?.Dispose();
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e) =>
        _logger?.LogError(e.Exception, "未观察到的异步任务异常");

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.LogError(e.Exception, "界面线程发生未处理异常");
        MessageBox.Show(e.Exception.Message, "wowBot 发生错误", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
