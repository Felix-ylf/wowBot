using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Extensions.Logging;

namespace cn.felix.wowBot.Client.Logging;

/// <summary>Owns the Serilog pipeline; disposed after services to drain pending file writes.</summary>
public sealed class AppLogging : IDisposable
{
    private readonly Serilog.Core.Logger _logger;
    private readonly IConfigurationRoot _configuration;
    private int _disposed;

    public AppLogging()
    {
        var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        if (string.IsNullOrWhiteSpace(environment))
        {
#if DEBUG
            environment = "Development";
#else
            environment = "Production";
#endif
        }

        _configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .AddJsonFile($"appsettings.{environment}.json", optional: true, reloadOnChange: true)
            .Build();
        try
        {
            _logger = new LoggerConfiguration()
                .ReadFrom.Configuration(_configuration)
                .CreateLogger();
            Factory = new SerilogLoggerFactory(_logger, dispose: false);
        }
        catch
        {
            (_configuration as IDisposable)?.Dispose();
            throw;
        }
    }

    public ILoggerFactory Factory { get; }
    public UiLogBuffer UiBuffer => UiLogBuffer.Instance;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Factory.Dispose();
        _logger.Dispose();
        (_configuration as IDisposable)?.Dispose();
    }
}
