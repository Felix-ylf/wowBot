using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using cn.felix.wowBot.client.Models;

namespace cn.felix.wowBot.client.Services;

/// <summary>配置与应用数据的落盘位置：%AppData%\wowBot\。</summary>
public static class AppPaths
{
    public static string Root { get; } = EnsureRoot();

    public static string SettingsFile => Path.Combine(Root, "settings.json");

    public static string LogDirectory => Path.Combine(Root, "logs");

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

    public BotSettings Load()
    {
        var settingsNode = JsonSerializer.SerializeToNode(new BotSettings(), Options)!.AsObject();
        ApplyFishingDefaults(settingsNode, LoadFishingDefaults());
        try
        {
            var file = AppPaths.SettingsFile;
            if (File.Exists(file))
            {
                if (JsonNode.Parse(File.ReadAllText(file)) is JsonObject persisted)
                {
                    foreach (var (key, value) in persisted)
                        settingsNode[key] = value?.DeepClone();
                    var settings = JsonSerializer.Deserialize<BotSettings>(settingsNode.ToJsonString(), Options);
                    if (settings is not null)
                    {
                        _logger.LogDebug("已读取配置 {SettingsPath}", file);
                        return settings;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取配置失败，将使用默认设置：{SettingsPath}", AppPaths.SettingsFile);
        }

        return JsonSerializer.Deserialize<BotSettings>(settingsNode.ToJsonString(), Options) ?? new BotSettings();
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
        try
        {
            File.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(settings, Options));
            _logger.LogDebug("配置已写入 {SettingsPath}", AppPaths.SettingsFile);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "保存配置失败：{SettingsPath}", AppPaths.SettingsFile);
        }
    }
}

