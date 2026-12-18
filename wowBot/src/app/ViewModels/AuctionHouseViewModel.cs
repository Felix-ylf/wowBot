using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using Prism.Commands;
using Prism.Mvvm;
using cn.felix.wowBot.Client.Models;
using cn.felix.wowBot.Client.Services;
using cn.felix.wowBot.Model.Auctions;

namespace cn.felix.wowBot.Client.ViewModels;

public sealed class AuctionHouseViewModel : BindableBase
{
    private readonly AuthenticationClient _api;
    private readonly BotSettings _settings;
    private readonly DispatcherTimer _filterTimer;
    private long? _selectedBatchId;
    private string _searchText = "", _minPrice = "", _maxPrice = "", _minLevel = "", _maxLevel = "", _minQuantity = "", _maxQuantity = "";
    private string _selectedQuality = "全部品质", _selectedTimeLeft = "全部时限", _statusText = "请登录服务器后查看离线拍卖行数据。";
    private bool _isBusy;
    private bool _isQueryPanelOpen;
    private int _page = 1, _totalCount;
    private int _requestVersion;

    public AuctionHouseViewModel(AuthenticationClient api, BotSettings settings)
    {
        _api = api;
        _settings = settings;
        Import = new AuctionImportViewModel(api, settings);
        Import.Imported += async batchId => await LoadBatchesAsync(batchId);
        _filterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _filterTimer.Tick += async (_, _) => { _filterTimer.Stop(); await LoadListingsAsync(); };
        ClearFiltersCommand = new DelegateCommand(async () => await ResetFiltersAsync());
        ToggleQueryPanelCommand = new DelegateCommand(() => IsQueryPanelOpen = !IsQueryPanelOpen);
        CloseQueryPanelCommand = new DelegateCommand(() => IsQueryPanelOpen = false);
        ApplyFiltersCommand = new DelegateCommand(async () => { IsQueryPanelOpen = false; _filterTimer.Stop(); await LoadListingsAsync(); }, () => SelectedBatchId.HasValue)
            .ObservesProperty(() => SelectedBatchId);
        PreviousPageCommand = new DelegateCommand(async () => { if (Page > 1) { Page--; await LoadListingsAsync(); } }, () => Page > 1).ObservesProperty(() => Page);
        NextPageCommand = new DelegateCommand(async () => { if (Page < PageCount) { Page++; await LoadListingsAsync(); } }, () => Page < PageCount).ObservesProperty(() => Page).ObservesProperty(() => TotalCount);
        _ = LoadBatchesAsync();
    }

    public ObservableCollection<AuctionBatchOption> Batches { get; } = [];
    public AuctionImportViewModel Import { get; }
    public ObservableCollection<AuctionListingRow> Listings { get; } = [];
    public string[] Qualities { get; } = ["全部品质", "普通", "优秀", "精良", "史诗", "传说", "神器", "传家宝", "未识别"];
    public string[] TimeLeftOptions { get; } = ["全部时限", "SHORT", "MEDIUM", "LONG", "VERY_LONG", "0", "1", "2", "3", "4"];
    public int BatchCount => Batches.Count;
    public int PageSize => 100;
    public int Page { get => _page; private set => SetProperty(ref _page, value); }
    public int TotalCount { get => _totalCount; private set { if (SetProperty(ref _totalCount, value)) { RaisePropertyChanged(nameof(PageCount)); RaisePropertyChanged(nameof(PageSummary)); NextPageCommand.RaiseCanExecuteChanged(); } } }
    public int PageCount => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public string PageSummary => TotalCount == 0 ? "0 条结果" : $"第 {Page}/{PageCount} 页 · 共 {TotalCount:N0} 条";
    public DelegateCommand ClearFiltersCommand { get; }
    public DelegateCommand ToggleQueryPanelCommand { get; }
    public DelegateCommand CloseQueryPanelCommand { get; }
    public DelegateCommand ApplyFiltersCommand { get; }
    public DelegateCommand PreviousPageCommand { get; }
    public DelegateCommand NextPageCommand { get; }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public bool IsBusy { get => _isBusy; private set => SetProperty(ref _isBusy, value); }
    public bool IsQueryPanelOpen { get => _isQueryPanelOpen; set => SetProperty(ref _isQueryPanelOpen, value); }
    public long? SelectedBatchId { get => _selectedBatchId; set { if (SetProperty(ref _selectedBatchId, value)) { Page = 1; _ = LoadListingsAsync(); } } }
    public string SearchText { get => _searchText; set => UpdateFilter(ref _searchText, value); }
    public string MinPrice { get => _minPrice; set => UpdateFilter(ref _minPrice, value); }
    public string MaxPrice { get => _maxPrice; set => UpdateFilter(ref _maxPrice, value); }
    public string MinLevel { get => _minLevel; set => UpdateFilter(ref _minLevel, value); }
    public string MaxLevel { get => _maxLevel; set => UpdateFilter(ref _maxLevel, value); }
    public string MinQuantity { get => _minQuantity; set => UpdateFilter(ref _minQuantity, value); }
    public string MaxQuantity { get => _maxQuantity; set => UpdateFilter(ref _maxQuantity, value); }
    public string SelectedQuality { get => _selectedQuality; set => UpdateFilter(ref _selectedQuality, value); }
    public string SelectedTimeLeft { get => _selectedTimeLeft; set => UpdateFilter(ref _selectedTimeLeft, value); }

    private void UpdateFilter(ref string field, string value)
    {
        if (!SetProperty(ref field, value)) return;
        Page = 1;
        _filterTimer.Stop();
        if (SelectedBatchId.HasValue) _filterTimer.Start();
    }

    private async Task LoadBatchesAsync(long? selectBatchId = null)
    {
        if (IsBusy && selectBatchId is null) return;
        if (string.IsNullOrWhiteSpace(_api.AccessToken)) { StatusText = "请先登录服务器，再查看拍卖行数据。"; return; }
        IsBusy = true;
        try
        {
            var batches = await _api.GetAsync<List<AuctionBatchResponse>>(_settings.ServerApiBaseUrl, "api/auctions/batches");
            Batches.Clear();
            foreach (var batch in batches)
            {
                var local = DateTime.SpecifyKind(batch.StartedAtUtc, DateTimeKind.Utc).ToLocalTime();
                Batches.Add(new(batch.Id, $"{local:yyyy-MM-dd HH:mm} · {batch.Region} · {StatusName(batch.Status)} · {batch.ListingCount:N0} 条", batch.Id));
            }
            RaisePropertyChanged(nameof(BatchCount));
            StatusText = Batches.Count == 0 ? "服务器上还没有拍卖行采集批次。" : $"已连接服务器 · 共 {Batches.Count} 个采集批次";
            SelectedBatchId = selectBatchId ?? Batches.FirstOrDefault()?.Id;
        }
        catch (Exception ex) { StatusText = ex.Message; }
        finally { IsBusy = false; }
    }

    private async Task LoadListingsAsync()
    {
        if (SelectedBatchId is not long batchId) { Listings.Clear(); TotalCount = 0; return; }
        var requestVersion = Interlocked.Increment(ref _requestVersion);
        IsBusy = true;
        try
        {
            var parameters = new List<string> { $"page={Page}", $"pageSize={PageSize}" };
            Add(parameters, "search", SearchText.Trim());
            AddLong(parameters, "minUnitPriceCopper", MinPrice); AddLong(parameters, "maxUnitPriceCopper", MaxPrice);
            AddInt(parameters, "minItemLevel", MinLevel); AddInt(parameters, "maxItemLevel", MaxLevel);
            AddLong(parameters, "minQuantity", MinQuantity); AddLong(parameters, "maxQuantity", MaxQuantity);
            if (TryQualityId(SelectedQuality, out var quality)) parameters.Add($"qualityId={quality}");
            if (SelectedTimeLeft != "全部时限") Add(parameters, "timeLeft", SelectedTimeLeft);
            var result = await _api.GetAsync<AuctionPageResponse<AuctionListingResponse>>(_settings.ServerApiBaseUrl,
                $"api/auctions/batches/{batchId}/listings?{string.Join("&", parameters)}");
            if (requestVersion != _requestVersion) return;
            Listings.Clear();
            foreach (var item in result.Items)
                Listings.Add(new(item.Id, item.Name, item.ItemId, item.QualityId, item.ItemLevel,
                    item.Context.HasValue ? $"情境 {item.Context}" : "基础款", item.Quantity, item.BuyoutCopper,
                    item.UnitPriceCopper, item.ComparableUnitPriceCopper, item.TimeLeft, item.House, item.Region, item.FetchedAtUtc));
            TotalCount = result.TotalCount;
            StatusText = $"服务器筛选完成 · {result.TotalCount:N0} 条匹配挂单";
        }
        catch (Exception ex) { if (requestVersion == _requestVersion) { Listings.Clear(); StatusText = ex.Message; } }
        finally { if (requestVersion == _requestVersion) IsBusy = false; }
    }

    private static void Add(List<string> query, string key, string value) { if (!string.IsNullOrWhiteSpace(value)) query.Add($"{key}={Uri.EscapeDataString(value)}"); }
    private static void AddLong(List<string> query, string key, string value) { if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) query.Add($"{key}={n}"); }
    private static void AddInt(List<string> query, string key, string value) { if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) query.Add($"{key}={n}"); }
    private static bool TryQualityId(string quality, out int id)
    {
        id = quality switch { "普通" => 1, "优秀" => 2, "精良" => 3, "史诗" => 4, "传说" => 5, "神器" => 6, "传家宝" => 7, _ => 0 };
        return id > 0;
    }
    private async Task ResetFiltersAsync()
    {
        _filterTimer.Stop();
        SetProperty(ref _searchText, string.Empty, nameof(SearchText));
        SetProperty(ref _minPrice, string.Empty, nameof(MinPrice));
        SetProperty(ref _maxPrice, string.Empty, nameof(MaxPrice));
        SetProperty(ref _minLevel, string.Empty, nameof(MinLevel));
        SetProperty(ref _maxLevel, string.Empty, nameof(MaxLevel));
        SetProperty(ref _minQuantity, string.Empty, nameof(MinQuantity));
        SetProperty(ref _maxQuantity, string.Empty, nameof(MaxQuantity));
        SetProperty(ref _selectedQuality, "全部品质", nameof(SelectedQuality));
        SetProperty(ref _selectedTimeLeft, "全部时限", nameof(SelectedTimeLeft));
        Page = 1;
        await LoadListingsAsync();
    }
    private static string StatusName(int status) => status switch { 2 => "完整", 3 => "部分完成", 4 => "失败", 1 => "采集中", _ => "待处理" };
}
