using System.Globalization;
using System.IO;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Display;
using Serilog.Formatting.Json;

namespace cn.felix.wowBot.Client.Logging;

/// <summary>Readable messages followed by every structured field, including fields used in the message.</summary>
public sealed class FileLogFormatter : ITextFormatter
{
    private readonly MessageTemplateTextFormatter _prefix;
    private readonly JsonValueFormatter _properties = new(typeTagName: null);

    public FileLogFormatter(string outputTemplate)
    {
        _prefix = new MessageTemplateTextFormatter(outputTemplate, CultureInfo.InvariantCulture);
    }

    public void Format(LogEvent logEvent, TextWriter output)
    {
        _prefix.Format(logEvent, output);
        _properties.Format(new StructureValue(logEvent.Properties.Select(p => new LogEventProperty(p.Key, p.Value))), output);
        output.WriteLine();
        if (logEvent.Exception is not null) output.WriteLine(logEvent.Exception);
    }
}
