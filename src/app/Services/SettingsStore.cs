using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using cn.felix.wowBot.Client.Models;

namespace cn.felix.wowBot.Client.Services;

/// <summary>配置与应用数据的落盘位置：%AppData%\wowBot\。</summary>
public static class AppPaths
{
    public static string Root { get; } = EnsureRoot();

    public static string SettingsFile => Path.Combine(Root, "settings.json");

    public static string FishingDirectory => GetModuleDirectory("AutoFishing");
    public static string FishingSettingsFile => Path.Combine(FishingDirectory, "settings.json");
    public static string FishingSampleFile => Path.Combine(FishingDirectory, "autoFishing-bite-sample.wav");

    /// <summary>每个模块使用稳定的目录名，避免随界面语言变化。</summary>
    public static string GetModuleDirectory(string moduleName)
    {
        if (string.IsNullOrWhiteSpace(moduleName) || moduleName is "." or ".."
            || moduleName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("模块名必须是有效的单级目录名。", nameof(moduleName));

        var directory = Path.Combine(Root, moduleName);
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string EnsureRoot()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "wowBot");

        Directory.CreateDirectory(dir);
        return dir;
    }
}

public interface ISettingsStore
{
    BotSettings Load();
    FishingParameterDefaults LoadFishingDefaults();
    void Save(BotSettings settings);
}

public sealed class SettingsStore : ISettingsStore
{
    private readonly ILogger<SettingsStore> _logger;

    public SettingsStore(ILogger<SettingsStore> logger) => _logger = logger;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true
    };

    private static readonly string[] GlobalProperties =
    [nameof(BotSettings.DisplayLanguage), nameof(BotSettings.DisplayTheme), nameof(BotSettings.ServerApiBaseUrl)];

    private static readonly string[] FishingProperties =
    [nameof(BotSettings.StartHotkey), nameof(BotSettings.StopHotkey), nameof(BotSettings.RecordHotkey),
        nameof(BotSettings.CastKey), nameof(BotSettings.InteractKey),
        nameof(BotSettings.AudioMatchThreshold), nameof(BotSettings.BiteTimeoutSeconds), nameof(BotSettings.MaxFish)];

    public BotSettings Load()
    {
        var settingsNode = JsonSerializer.SerializeToNode(new BotSettings(), Options)!.AsObject();
        ApplyFishingDefaults(settingsNode, LoadFishingDefaults());
        LoadScope(settingsNode, AppPaths.SettingsFile, GlobalProperties);
        LoadScope(settingsNode, AppPaths.FishingSettingsFile, FishingProperties);
        var settings = JsonSerializer.Deserialize<BotSettings>(settingsNode.ToJsonString(), Options) ?? new BotSettings();
        var shortcuts = new[] { settings.StartHotkey, settings.StopHotkey, settings.RecordHotkey };
        var codes = new HashSet<ushort>();
        if (shortcuts.Any(text => !InputService.TryGetVirtualKey(text, out var code) || code == 0x7B || !codes.Add(code)))
        {
            _logger.LogWarning("快捷键配置无效，恢复默认快捷键");
            settings.StartHotkey = "F8";
            settings.StopHotkey = "F9";
            settings.RecordHotkey = "F10";
        }
        return settings;
    }

    private void LoadScope(JsonObject settingsNode, string file, string[] properties)
    {
        try
        {
            if (File.Exists(file))
            {
                var persisted = JsonNode.Parse(File.ReadAllText(file)) as JsonObject
                    ?? throw new InvalidDataException("配置必须是 JSON 对象。");
                var candidate = settingsNode.DeepClone().AsObject();
                foreach (var key in properties)
                    if (persisted.TryGetPropertyValue(key, out var value))
                        candidate[key] = value?.DeepClone();
                // 验证整个作用域后再应用，损坏的模块配置不会影响全局设置。
                _ = JsonSerializer.Deserialize<BotSettings>(candidate.ToJsonString(), Options);
                foreach (var key in properties)
                    settingsNode[key] = candidate[key]?.DeepClone();
                _logger.LogDebug("已读取配置 {SettingsPath}", file);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取配置失败，将使用默认设置：{SettingsPath}", file);
        }
    }

    public FishingParameterDefaults LoadFishingDefaults()
    {
        const string resourceName = "WowBot.Configuration.fishing-parameters.json";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException($"Missing embedded defaults resource: {resourceName}");
        var defaults = JsonSerializer.Deserialize<FishingParameterDefaults>(stream, Options)
            ?? throw new InvalidDataException($"Could not read embedded defaults resource: {resourceName}");
        defaults.Validate();
        return defaults;
    }

    private static void ApplyFishingDefaults(JsonObject settings, FishingParameterDefaults defaults)
    {
        defaults.Validate();
        settings[nameof(BotSettings.CastKey)] = defaults.CastKey;
        settings[nameof(BotSettings.InteractKey)] = defaults.InteractKey;
        settings[nameof(BotSettings.AudioMatchThreshold)] = defaults.AudioMatchThreshold;
        settings[nameof(BotSettings.BiteTimeoutSeconds)] = defaults.BiteTimeoutSeconds;
        settings[nameof(BotSettings.MaxFish)] = defaults.MaxFish;
    }

    public void Save(BotSettings settings)
    {
        var node = JsonSerializer.SerializeToNode(settings, Options)!.AsObject();
        SaveScope(node, AppPaths.SettingsFile, GlobalProperties);
        SaveScope(node, AppPaths.FishingSettingsFile, FishingProperties);
    }

    private void SaveScope(JsonObject settings, string file, string[] properties)
    {
        try
        {
            var scoped = new JsonObject();
            foreach (var key in properties)
                scoped[key] = settings[key]?.DeepClone();
            File.WriteAllText(file, scoped.ToJsonString(Options));
            _logger.LogDebug("配置已写入 {SettingsPath}", file);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "保存配置失败：{SettingsPath}", file);
        }
    }
}

