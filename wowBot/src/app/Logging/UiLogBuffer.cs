using System.Globalization;
using Serilog.Core;
using Serilog.Events;

namespace cn.felix.wowBot.Client.Logging;

/// <summary>A bounded handoff from logging threads to the UI. No WPF objects are touched here.</summary>
public sealed class UiLogBuffer : ILogEventSink
{
    // JSON configuration and the UI must use the same buffer instance.
    public static UiLogBuffer Instance { get; } = new();

    public const int Capacity = 400;
    private readonly object _gate = new();
    private readonly Queue<string> _pending = new();

    public event Action? EntriesAvailable;

    public void Emit(LogEvent logEvent)
    {
        var level = logEvent.Level switch
        {
            LogEventLevel.Warning => "WRN",
            LogEventLevel.Error => "ERR",
            LogEventLevel.Fatal => "FTL",
            _ => "INF"
        };
        var text = $"{logEvent.Timestamp.LocalDateTime:HH:mm:ss}  [{level}] {logEvent.RenderMessage(CultureInfo.InvariantCulture)}";
        if (logEvent.Exception is not null) text += " · " + logEvent.Exception.Message;
        lock (_gate)
        {
            _pending.Enqueue(text);
            while (_pending.Count > Capacity) _pending.Dequeue();
        }
        EntriesAvailable?.Invoke();
    }

    public IReadOnlyList<string> Drain()
    {
        lock (_gate)
        {
            var entries = _pending.ToArray();
            _pending.Clear();
            return entries;
        }
    }
}
