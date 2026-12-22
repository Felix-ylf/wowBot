using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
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
    private ListingQuery? _appliedQuery;
    private long? _selectedBatchId = 0;
    private string _searchText = "", _minPrice = "", _maxPrice = "", _minLevel = "", _maxLevel = "", _minQuantity = "", _maxQuantity = "";
    private string _selectedQuality = "全部品质", _statusText = "输入商品或筛选条件后查询，可查看全部批次的采集记录。";
    private bool _isLoadingBatches, _isLoadingListings;
    private bool _isQueryPanelOpen;
    private int _page = 1, _totalCount;
    private int _requestVersion;
    private int _batchRequestVersion;
    private bool _updatingBatchOptions;
    private bool _loadFailed;
    private bool _isSelectingAllBatches;

    public AuctionHouseViewModel(AuthenticationClient api, BotSettings settings)
    {
        _api = api;
        _settings = settings;
        Import = new AuctionImportViewModel(api, settings);
        ClearFiltersCommand = new DelegateCommand(ResetFilters);
        ToggleQueryPanelCommand = new DelegateCommand(() => IsQueryPanelOpen = !IsQueryPanelOpen);
        CloseQueryPanelCommand = new DelegateCommand(() => IsQueryPanelOpen = false);
        ApplyFiltersCommand = new DelegateCommand(async () =>
        {
            if (IsBusy) return;
            _appliedQuery = CreateQuery(SelectedBatchId is > 0 ? SelectedBatchId : null);
            Page = 1;
            IsQueryPanelOpen = false;
            await LoadListingsAsync();
        }, () => !IsBusy)
            .ObservesProperty(() => SelectedBatchId).ObservesProperty(() => IsBusy);
        LoadMoreCommand = new DelegateCommand(async () => await LoadMoreAsync(), () => !IsBusy && _appliedQuery != null && Listings.Count < TotalCount).ObservesProperty(() => IsBusy);
        DeleteBatchesCommand = new DelegateCommand(async () => await DeleteSelectedBatchesAsync(), () => SelectedBatchCount > 0 && !IsBusy)
            .ObservesProperty(() => SelectedBatchCount).ObservesProperty(() => IsBusy);
        SelectAllBatchesCommand = new DelegateCommand(() => IsSelectingAllBatches = !IsSelectingAllBatches);
        RefreshBatchesCommand = new DelegateCommand(async () => await RefreshBatchesAsync(), () => !IsBusy)
            .ObservesProperty(() => IsBusy);
    }

    public ObservableCollection<AuctionBatchOption> Batches { get; } = [];
    public ObservableCollection<AuctionBatchOption> QueryBatches { get; } = [new(0, "全部批次", 0)];
    public AuctionImportViewModel Import { get; }
    public ObservableCollection<AuctionListingRow> Listings { get; } = [];
    public string[] Qualities { get; } = ["全部品质", "普通", "优秀", "精良", "史诗", "传说", "神器", "传家宝", "未识别"];
    public int BatchCount => Batches.Count;
    public int SelectedBatchCount => Batches.Count(x => x.IsSelected);
    public string SelectedBatchSummary => SelectedBatchCount == 0 ? "请选择要删除的批次" : $"已选择 {SelectedBatchCount} 个批次";
    public int PageSize => 100;
    public int Page
    {
        get => _page;
        private set
        {
            if (SetProperty(ref _page, value)) RaisePropertyChanged(nameof(PageSummary));
        }
    }
    public int TotalCount { get => _totalCount; private set { if (SetProperty(ref _totalCount, value)) { RaisePropertyChanged(nameof(PageCount)); RaisePropertyChanged(nameof(PageSummary)); LoadMoreCommand.RaiseCanExecuteChanged(); } } }
    public int PageCount => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public string PageSummary => $"已加载 {Listings.Count:N0} / {TotalCount:N0} 条" + (TotalCount > 0 && Listings.Count >= TotalCount ? " · 已全部加载" : "");
    public DelegateCommand ClearFiltersCommand { get; }
    public DelegateCommand ToggleQueryPanelCommand { get; }
    public DelegateCommand CloseQueryPanelCommand { get; }
    public DelegateCommand ApplyFiltersCommand { get; }
    public DelegateCommand LoadMoreCommand { get; }
    public DelegateCommand DeleteBatchesCommand { get; }
    public DelegateCommand SelectAllBatchesCommand { get; }
    public DelegateCommand RefreshBatchesCommand { get; }
    public bool IsSelectingAllBatches
    {
        get => _isSelectingAllBatches;
        set
        {
            if (!SetProperty(ref _isSelectingAllBatches, value)) return;
            foreach (var batch in Batches) batch.IsSelected = value;
            RaisePropertyChanged(nameof(SelectedBatchCount));
            RaisePropertyChanged(nameof(SelectedBatchSummary));
            DeleteBatchesCommand.RaiseCanExecuteChanged();
        }
    }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public bool IsBusy => _isLoadingBatches || _isLoadingListings;
    private bool IsLoadingBatches
    {
        get => _isLoadingBatches;
        set { if (SetProperty(ref _isLoadingBatches, value)) RaisePropertyChanged(nameof(IsBusy)); }
    }
    private bool IsLoadingListings
    {
        get => _isLoadingListings;
        set { if (SetProperty(ref _isLoadingListings, value)) RaisePropertyChanged(nameof(IsBusy)); }
    }
    public bool IsQueryPanelOpen { get => _isQueryPanelOpen; set => SetProperty(ref _isQueryPanelOpen, value); }
    public long? SelectedBatchId { get => _selectedBatchId; set { if (!_updatingBatchOptions) SetProperty(ref _selectedBatchId, value); } }
    public string SearchText { get => _searchText; set => UpdateFilter(ref _searchText, value); }
    public string MinPrice { get => _minPrice; set => UpdateFilter(ref _minPrice, value); }
    public string MaxPrice { get => _maxPrice; set => UpdateFilter(ref _maxPrice, value); }
    public string MinLevel { get => _minLevel; set => UpdateFilter(ref _minLevel, value); }
    public string MaxLevel { get => _maxLevel; set => UpdateFilter(ref _maxLevel, value); }
    public string MinQuantity { get => _minQuantity; set => UpdateFilter(ref _minQuantity, value); }
    public string MaxQuantity { get => _maxQuantity; set => UpdateFilter(ref _maxQuantity, value); }
    public string SelectedQuality { get => _selectedQuality; set => UpdateFilter(ref _selectedQuality, value); }

    private void UpdateFilter(ref string field, string value)
    {
        SetProperty(ref field, value);
    }

    public Task RefreshBatchesAsync() => LoadBatchesAsync();

    private async Task LoadBatchesAsync()
    {
        var requestVersion = Interlocked.Increment(ref _batchRequestVersion);
        var accessToken = _api.AccessToken;
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            Batches.Clear();
            RaisePropertyChanged(nameof(BatchCount));
            SelectedBatchId = null;
            StatusText = "请先登录服务器，再查看拍卖行数据。";
            IsLoadingBatches = false;
            return;
        }
        IsLoadingBatches = true;
        try
        {
            var batches = await _api.GetAsync<List<AuctionBatchResponse>>(_settings.ServerApiBaseUrl, "api/auctions/batches");
            if (requestVersion != _batchRequestVersion || accessToken != _api.AccessToken) return;
            var preferredBatchId = SelectedBatchId;
            // Replacing options can clear the ComboBox selection through its two-way binding.
            // Ignore that temporary change so a refresh preserves the current page and results.
            _updatingBatchOptions = true;
            try
            {
                Batches.Clear();
                QueryBatches.Clear();
                QueryBatches.Add(new(0, "全部批次", 0));
                foreach (var batch in batches)
                {
                    var local = DateTime.SpecifyKind(batch.StartedAtUtc, DateTimeKind.Utc).ToLocalTime();
                    var option = new AuctionBatchOption(batch.Id, $"{local:yyyy-MM-dd HH:mm} · {batch.Region} · {StatusName(batch.Status)} · {batch.ListingCount:N0} 组价格档位", batch.ListingCount);
                    option.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName != nameof(AuctionBatchOption.IsSelected)) return;
                        RaisePropertyChanged(nameof(SelectedBatchCount));
                        RaisePropertyChanged(nameof(SelectedBatchSummary));
                        DeleteBatchesCommand.RaiseCanExecuteChanged();
                    };
                    Batches.Add(option);
                    QueryBatches.Add(option);
                }
            }
            finally { _updatingBatchOptions = false; }
            RaisePropertyChanged(nameof(BatchCount));
            StatusText = Batches.Count == 0 ? "服务器上还没有拍卖行采集批次。" : $"已连接服务器 · 共 {Batches.Count} 个采集批次";
            SelectedBatchId = Batches.Any(x => x.Id == preferredBatchId) ? preferredBatchId : 0;
            RaisePropertyChanged(nameof(SelectedBatchId));
        }
        catch (Exception ex) { if (requestVersion == _batchRequestVersion && accessToken == _api.AccessToken) StatusText = ex.Message; }
        finally { if (requestVersion == _batchRequestVersion) IsLoadingBatches = false; }
    }

    private async Task DeleteSelectedBatchesAsync()
    {
        var selected = Batches.Where(x => x.IsSelected).ToList();
        if (selected.Count == 0 || IsBusy) return;
        var listingCount = selected.Sum(x => x.Listings);
        var confirm = MessageBox.Show($"确定删除选中的 {selected.Count} 个采集批次及其 {listingCount:N0} 条挂单吗？此操作不可撤销。",
            "删除采集批次", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (confirm != MessageBoxResult.Yes) return;

        IsLoadingBatches = true;
        try
        {
            await _api.DeleteAsync(_settings.ServerApiBaseUrl, "api/auctions/batches", new { batchIds = selected.Select(x => x.Id).ToArray() });
            var selectedCurrentBatch = _appliedQuery != null && (!_appliedQuery.BatchId.HasValue || selected.Any(x => x.Id == _appliedQuery.BatchId));
            if (selectedCurrentBatch)
            {
                Interlocked.Increment(ref _requestVersion);
                _appliedQuery = null;
                Listings.Clear();
                TotalCount = 0;
            }
            StatusText = $"已删除 {selected.Count} 个采集批次及其挂单数据。";
            IsSelectingAllBatches = false;
            await LoadBatchesAsync();
            StatusText = $"已删除 {selected.Count} 个采集批次及其挂单数据。当前剩余 {Batches.Count} 个批次。";
        }
        catch (Exception ex) { StatusText = $"删除失败：{ex.Message}"; }
        finally { IsLoadingBatches = false; }
    }

    private sealed record ListingQuery(long? BatchId, string Parameters);

    private ListingQuery CreateQuery(long? batchId)
    {
        var parameters = new List<string>();
        Add(parameters, "search", SearchText.Trim());
        AddLong(parameters, "minUnitPriceCopper", MinPrice); AddLong(parameters, "maxUnitPriceCopper", MaxPrice);
        AddInt(parameters, "minItemLevel", MinLevel); AddInt(parameters, "maxItemLevel", MaxLevel);
        AddLong(parameters, "minQuantity", MinQuantity); AddLong(parameters, "maxQuantity", MaxQuantity);
        if (TryQualityId(SelectedQuality, out var quality)) parameters.Add($"qualityId={quality}");
        return new(batchId, string.Join("&", parameters));
    }

    public async Task LoadMoreAsync(bool automatic = false)
    {
        if (IsBusy || _appliedQuery == null || Listings.Count >= TotalCount || (automatic && _loadFailed)) return;
        await LoadListingsAsync(append: true);
    }

    private async Task LoadListingsAsync(bool append = false)
    {
        if (_appliedQuery is not { } query) return;
        var requestVersion = Interlocked.Increment(ref _requestVersion);
        var accessToken = _api.AccessToken;
        var nextPage = append ? Page + 1 : 1;
        IsLoadingListings = true;
        if (!append)
        {
            Listings.Clear();
            TotalCount = 0;
            Page = 1;
            RaisePropertyChanged(nameof(PageSummary));
        }
        StatusText = append ? "正在加载更多商品…" : "正在查询商品…";
        try
        {
            var result = await _api.GetAsync<AuctionPageResponse<AuctionListingResponse>>(_settings.ServerApiBaseUrl,
                $"api/auctions/listings?page={nextPage}&pageSize={PageSize}&{query.Parameters}" + (query.BatchId.HasValue ? $"&batchId={query.BatchId}" : ""));
            if (requestVersion != _requestVersion || accessToken != _api.AccessToken) return;
            foreach (var item in result.Items)
                Listings.Add(new(item.Id, item.Name, item.ItemId, item.QualityId, item.ItemLevel,
                    $"变体 {item.VariantId}", item.Quantity, item.UnitPriceCopper,
                    item.House, item.Region, item.FetchedAtUtc));
            Page = nextPage;
            TotalCount = result.Items.Count == 0 ? Listings.Count : result.TotalCount;
            _loadFailed = false;
            StatusText = TotalCount == 0 ? "没有符合条件的商品。" : Listings.Count >= TotalCount
                ? "已加载全部查询结果。" : "向下滚动自动加载更多商品。";
        }
        catch (Exception ex)
        {
            if (requestVersion == _requestVersion && accessToken == _api.AccessToken)
            {
                _loadFailed = true;
                StatusText = append ? "加载失败，已保留现有结果；点击继续加载重试：" + ex.Message : "查询失败：" + ex.Message;
            }
        }
        finally
        {
            if (requestVersion == _requestVersion)
            {
                IsLoadingListings = false;
                RaisePropertyChanged(nameof(PageSummary));
                LoadMoreCommand.RaiseCanExecuteChanged();
            }
        }
    }

    private static void Add(List<string> query, string key, string value) { if (!string.IsNullOrWhiteSpace(value)) query.Add($"{key}={Uri.EscapeDataString(value)}"); }
    private static void AddLong(List<string> query, string key, string value) { if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) query.Add($"{key}={n}"); }
    private static void AddInt(List<string> query, string key, string value) { if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) query.Add($"{key}={n}"); }
    private static bool TryQualityId(string quality, out int id)
    {
        id = quality switch { "普通" => 1, "优秀" => 2, "精良" => 3, "史诗" => 4, "传说" => 5, "神器" => 6, "传家宝" => 7, _ => 0 };
        return id > 0;
    }
    private void ResetFilters()
    {
        SetProperty(ref _searchText, string.Empty, nameof(SearchText));
        SetProperty(ref _minPrice, string.Empty, nameof(MinPrice));
        SetProperty(ref _maxPrice, string.Empty, nameof(MaxPrice));
        SetProperty(ref _minLevel, string.Empty, nameof(MinLevel));
        SetProperty(ref _maxLevel, string.Empty, nameof(MaxLevel));
        SetProperty(ref _minQuantity, string.Empty, nameof(MinQuantity));
        SetProperty(ref _maxQuantity, string.Empty, nameof(MaxQuantity));
        SetProperty(ref _selectedQuality, "全部品质", nameof(SelectedQuality));
    }
    private static string StatusName(int status) => status switch { 2 => "完整", 3 => "部分完成", 4 => "失败", 1 => "采集中", _ => "待处理" };
}
