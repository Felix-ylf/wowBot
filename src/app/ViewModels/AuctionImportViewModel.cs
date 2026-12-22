using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Prism.Commands;
using Prism.Mvvm;
using cn.felix.wowBot.Client.Models;
using cn.felix.wowBot.Client.Services;
using cn.felix.wowBot.Model.Auctions;

namespace cn.felix.wowBot.Client.ViewModels;

public sealed class AuctionImportViewModel : BindableBase
{
    private readonly AuthenticationClient _api;
    private readonly BotSettings _settings;
    private const string Region = "cn";
    private string _directory = "", _status = "选择 SavedVariables 目录，读取 AuctionatorDT.lua。";
    private string _summary = "尚未读取文件。";
    private string _realmIfMissing = "无限版本 PVE规则集";
    private string? _selectedFile;
    private bool _busy;
    private AuctionExport? _export;
    private readonly string _settingsFile = Path.Combine(AppPaths.GetModuleDirectory("AuctionHouse"), "import.json");

    public AuctionImportViewModel(AuthenticationClient api, BotSettings settings)
    {
        _api = api; _settings = settings;
        BrowseCommand = new DelegateCommand(Browse, () => CanEdit).ObservesProperty(() => CanEdit);
        RefreshFilesCommand = new DelegateCommand(RefreshFiles, () => CanEdit).ObservesProperty(() => CanEdit);
        ReadCommand = new DelegateCommand(async () => await ReadAsync(), () => CanEdit && SelectedFile is not null)
            .ObservesProperty(() => CanEdit).ObservesProperty(() => SelectedFile);
        SubmitCommand = new DelegateCommand(async () => await SubmitAsync(), () => CanEdit && _export is not null).ObservesProperty(() => CanEdit);
        try
        {
            if (File.Exists(_settingsFile))
            {
                var saved = JsonSerializer.Deserialize<ImportSettings>(File.ReadAllText(_settingsFile));
                _directory = saved?.Directory ?? "";
            }
        }
        catch (Exception ex) { Status = "读取导入设置失败：" + ex.Message; }
        if (System.IO.Directory.Exists(_directory)) RefreshFiles();
    }

    public event Func<long, Task>? Imported;
    public ObservableCollection<string> Files { get; } = [];
    public ObservableCollection<AuctionExportListing> Preview { get; } = [];
    public DelegateCommand BrowseCommand { get; }
    public DelegateCommand RefreshFilesCommand { get; }
    public DelegateCommand ReadCommand { get; }
    public DelegateCommand SubmitCommand { get; }
    public string DirectoryPath { get => _directory; set { if (SetProperty(ref _directory, value)) { Files.Clear(); SelectedFile = null; Invalidate(); } } }
    public string? SelectedFile { get => _selectedFile; set { if (SetProperty(ref _selectedFile, value)) Invalidate(); } }
    public string RealmIfMissing { get => _realmIfMissing; set { if (SetProperty(ref _realmIfMissing, value)) Invalidate(); } }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }
    public bool IsBusy { get => _busy; private set { if (SetProperty(ref _busy, value)) RaisePropertyChanged(nameof(CanEdit)); } }
    public bool CanEdit => !IsBusy;

    private void Invalidate()
    {
        _export = null; Preview.Clear(); Summary = "尚未读取文件。"; SubmitCommand.RaiseCanExecuteChanged();
    }
    private void Browse()
    {
        var dialog = new OpenFolderDialog { Title = "选择含 Lua 文件的 SavedVariables 目录" };
        if (dialog.ShowDialog() == true) { DirectoryPath = dialog.FolderName; RefreshFiles(); }
    }
    private void SaveSettings()
    {
        var temp = _settingsFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new ImportSettings(DirectoryPath, Region)));
        File.Move(temp, _settingsFile, true);
    }
    private void RefreshFiles()
    {
        try
        {
            Invalidate(); SelectedFile = null; Files.Clear();
            if (!System.IO.Directory.Exists(DirectoryPath)) throw new DirectoryNotFoundException("读取目录不存在。");
            var files = System.IO.Directory.EnumerateFiles(DirectoryPath, "*", SearchOption.TopDirectoryOnly)
                .Where(x => Path.GetExtension(x).Equals(".lua", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(File.GetLastWriteTimeUtc).ToList();
            foreach (var path in files) Files.Add(Path.GetFileName(path));
            SelectedFile = Files.FirstOrDefault(x => x.Equals("AuctionatorDT.lua", StringComparison.OrdinalIgnoreCase));
            SaveSettings();
            Status = Files.Count == 0 ? "目录已保存，未找到 .lua 文件。" : $"目录已保存，找到 {Files.Count} 个候选文件。";
        }
        catch (Exception ex) { Status = ex.Message; }
    }
    private async Task ReadAsync()
    {
        if (IsBusy || SelectedFile is null) return;
        IsBusy = true; Invalidate(); Status = "正在读取并校验文件…";
        try
        {
            SaveSettings();
            var path = Path.Combine(DirectoryPath, SelectedFile);
            var realmIfMissing = RealmIfMissing;
            _export = await Task.Run(() => AuctionExportReader.ReadAsync(path, realmIfMissing: realmIfMissing));
            foreach (var row in AuctionPriceAggregation.Aggregate(_export).Take(100)) Preview.Add(row);
            Summary = $"{_export.Realm} · {_export.Faction} · {DateTimeOffset.FromUnixTimeSeconds(_export.CapturedAt).LocalDateTime:yyyy-MM-dd HH:mm:ss} · {_export.Listings.Count:N0} 条导出记录 / {_export.Listings.Select(x => x.ItemId).Distinct().Count():N0} 种物品 · 跳过 {_export.SkippedCount} 条";
            Status = "解析完成，下方预览前 100 条；提交后按同物品同单价汇总入库。";
        }
        catch (Exception ex) { Invalidate(); Status = "读取失败：" + ex.Message; }
        finally { IsBusy = false; SubmitCommand.RaiseCanExecuteChanged(); }
    }
    private async Task SubmitAsync()
    {
        if (IsBusy || _export is null) return;
        IsBusy = true; Status = "正在提交数据并等待数据库写入…";
        AuctionImportResponse? result = null;
        try
        {
            SaveSettings();
            var request = new AuctionImportRequest { Region = Region, Export = _export };
            request.Validate();
            result = await _api.PostAsync<AuctionImportResponse>(_settings.ServerApiBaseUrl, "api/auctions/imports", request);
            Status = result.AlreadyImported
                ? $"这份扫描已经导入，无需重复写入。批次 {result.BatchId} · {result.ListingCount:N0} 条。"
                : $"入库成功：批次 {result.BatchId} · {result.ListingCount:N0} 组价格档位。可在市场查询页查看。";
        }
        catch (OperationCanceledException) { Status = "请求超时，结果尚未确认。可重新提交同一份数据，服务端会防止重复入库。"; }
        catch (Exception ex) { Status = "提交失败：" + ex.Message; }
        finally { IsBusy = false; }
        if (result is not null && Imported is not null)
        {
            try { await Imported(result.BatchId); }
            catch (Exception ex) { Status += " 刷新批次失败：" + ex.Message; }
        }
    }
    private sealed record ImportSettings(string Directory, string Region);
}
