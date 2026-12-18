using System.IO;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace cn.felix.wowBot.Client.Logging;

/// <summary>Owns the Serilog pipeline; disposed after services to drain pending file writes.</summary>
public sealed class AppLogging : IDisposable
{
    private readonly Serilog.Core.Logger _logger;
    private int _disposed;

    public AppLogging(string directory, long fileSizeLimitBytes = 10 * 1024 * 1024,
        int retainedFileCountLimit = 60)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "wowbot-.log");
        _logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .Enrich.FromLogContext()
            .Enrich.WithProperty("ProcessId", Environment.ProcessId)
            .WriteTo.Sink(UiBuffer, restrictedToMinimumLevel: LogEventLevel.Information)
            .WriteTo.Async(sinks => sinks.File(new FileLogFormatter(), path,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: fileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: retainedFileCountLimit,
                retainedFileTimeLimit: TimeSpan.FromDays(14),
                shared: true),
                bufferSize: 10000, blockWhenFull: false)
            .CreateLogger();
        Factory = new SerilogLoggerFactory(_logger, dispose: false);
    }

    public ILoggerFactory Factory { get; }
    public UiLogBuffer UiBuffer { get; } = new();

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Factory.Dispose();
        _logger.Dispose();
    }
}
