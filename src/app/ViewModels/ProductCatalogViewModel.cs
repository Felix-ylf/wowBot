using System.Collections.ObjectModel;
using System.Globalization;
using Prism.Commands;
using Prism.Mvvm;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using cn.felix.wowBot.Client.Models;
using cn.felix.wowBot.Client.Services;
using cn.felix.wowBot.Model.Auctions;

namespace cn.felix.wowBot.Client.ViewModels;

public sealed class ProductCatalogViewModel : BindableBase
{
    private readonly AuthenticationClient _api;
    private readonly BotSettings _settings;
    private bool _busy;
    private AuctionProductResponse? _selected;
    private string _status = "点击查询，读取已上传拍卖行数据中的商品。", _summary = "请选择商品，然后查看商业分析报告。";
    private int _page = 1, _total;
    private string _appliedSearch = "", _category = "";
    private bool _loadFailed;
    private ISeries[] _prices = [], _quantities = [];
    public ProductCatalogViewModel(AuthenticationClient api, BotSettings settings)
    {
        _api = api; _settings = settings;
        SearchCommand = new DelegateCommand(async () => { _page = 1; _appliedSearch = Search.Trim(); await RefreshAsync(); }, () => !Busy).ObservesProperty(() => Busy);
        LoadMoreCommand = new DelegateCommand(async () => await LoadMoreAsync(), () => !Busy && Products.Count < _total).ObservesProperty(() => Busy);
        ReportCommand = new DelegateCommand(async () => await ReportAsync(), () => !Busy && Selected != null).ObservesProperty(() => Busy).ObservesProperty(() => Selected);
    }
    public ObservableCollection<AuctionProductResponse> Products { get; } = [];
    public ObservableCollection<ProductGroupNode> Groups { get; } = [];
    private void BuildGroups(IEnumerable<AuctionProductCategory> categories)
    {
        Groups.Clear();
        var rows = categories.ToList();
        Groups.Add(new ProductGroupNode($"全部商品（{rows.Sum(x => x.Count)}）", ""));
        foreach (var row in rows.OrderBy(x => x.ClassId))
        {
            var node = new ProductGroupNode($"{Category(row.ClassId)}（{row.Count}）", row.ClassId?.ToString(CultureInfo.InvariantCulture) ?? "unknown");
            Groups.Add(node);
        }
    }
    public async Task SelectCategoryAsync(ProductGroupNode node)
    {
        if (Busy || _category == node.Key) return;
        _category = node.Key;
        await LoadAsync();
    }
    private async Task RefreshAsync()
    {
        Busy = true;
        try
        {
            var token = _api.AccessToken;
            var categories = await _api.GetAsync<List<AuctionProductCategory>>(_settings.ServerApiBaseUrl,
                $"api/auctions/products?categoriesOnly=true&search={Uri.EscapeDataString(_appliedSearch)}");
            if (token != _api.AccessToken) return;
            BuildGroups(categories);
        }
        catch (Exception ex) { Status = "分类加载失败：" + ex.Message; return; }
        finally { Busy = false; }
        await LoadAsync();
    }
    public async Task LoadMoreAsync(bool automatic = false)
    {
        if (Busy || Products.Count >= _total || (automatic && _loadFailed)) return;
        await LoadAsync(true);
    }
    private static string Category(int? id) => id switch
    {
        0 => "消耗品", 1 => "容器", 2 => "武器", 3 => "珠宝", 4 => "护甲", 5 => "材料",
        6 => "弹药", 7 => "商品", 8 => "物品强化", 9 => "配方", 11 => "箭袋", 12 => "任务",
        13 => "钥匙", 15 => "杂项", 16 => "雕文", 17 => "战斗宠物", 18 => "时光徽章",
        null => "未分类", _ => $"其他分类 {id}"
    };
    public string Search { get; set; } = "";
    private int _selectedTabIndex; public int SelectedTabIndex { get => _selectedTabIndex; set => SetProperty(ref _selectedTabIndex, value); }
    public AuctionProductResponse? Selected { get => _selected; set { if (SetProperty(ref _selected, value)) ClearReport(); } }
    public bool Busy { get => _busy; private set => SetProperty(ref _busy, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }
    public string PageSummary => $"已显示 {Products.Count:N0} / {_total:N0} 条商品 · 向下滚动继续加载";
    public ISeries[] Prices { get => _prices; private set => SetProperty(ref _prices, value); }
    public ISeries[] Quantities { get => _quantities; private set => SetProperty(ref _quantities, value); }
    public Axis[] TimeAxes { get; } = [new Axis { TextSize = 12, LabelsPaint = new SolidColorPaint(SKColor.Parse("#A6AFC2")), SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#2B3343")), Labeler = FormatTimeLabel, MinStep = TimeSpan.FromHours(1).Ticks }];
    private static string FormatTimeLabel(double value)
    {
        // Empty charts and axis padding can produce negative or non-finite ticks.
        // Check the upper bound after conversion: double rounds DateTime.MaxValue up.
        if (!double.IsFinite(value) || value < 0 || value >= long.MaxValue) return string.Empty;
        var ticks = (long)value;
        return ticks <= DateTime.MaxValue.Ticks
            ? new DateTime(ticks).ToString("MM-dd HH:mm", CultureInfo.CurrentCulture)
            : string.Empty;
    }
    public Axis[] PriceAxes { get; } = [new Axis { TextSize = 12, LabelsPaint = new SolidColorPaint(SKColor.Parse("#A6AFC2")), SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#2B3343")), Name = "金币 / 件", MinLimit = 0 }];
    public Axis[] QuantityAxes { get; } = [new Axis { TextSize = 12, LabelsPaint = new SolidColorPaint(SKColor.Parse("#A6AFC2")), SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#2B3343")), Name = "在售数量", MinLimit = 0 }];
    public DelegateCommand SearchCommand { get; }
    public DelegateCommand LoadMoreCommand { get; }
    public DelegateCommand ReportCommand { get; }
    private void ClearReport() { Prices = []; Quantities = []; Summary = "请在商品 Tab 选中商品并点击查看分析。"; }
    private async Task LoadAsync(bool append = false)
    {
        Busy = true;
        if (!append) { _page = 0; _total = 0; Products.Clear(); Selected = null; ClearReport(); }
        var nextPage = _page + 1;
        var token = _api.AccessToken;
        try
        {
            var result = await _api.GetAsync<AuctionPageResponse<AuctionProductResponse>>(_settings.ServerApiBaseUrl,
                $"api/auctions/products?search={Uri.EscapeDataString(_appliedSearch)}&category={Uri.EscapeDataString(_category)}&page={nextPage}&pageSize=50");
            if (token != _api.AccessToken) return;
            foreach (var product in result.Items) Products.Add(product);
            _page = nextPage;
            _total = result.Items.Count == 0 ? Products.Count : result.TotalCount;
            _loadFailed = false;
            Status = _total == 0 ? "当前分类没有匹配的商品。" : Products.Count >= _total ? "已加载全部商品。" : "向下滚动自动加载更多商品。";
        }
        catch (Exception ex) { _loadFailed = true; Status = "加载失败，可点击继续加载重试：" + ex.Message; }
        finally { Busy = false; RaisePropertyChanged(nameof(PageSummary)); }
    }
    private async Task ReportAsync()
    {
        ClearReport();
        if (Selected is not { } product) return;
        SelectedTabIndex = 1; Busy = true;
        var token = _api.AccessToken;
        try
        {
            var report = await _api.GetAsync<AuctionProductReport>(_settings.ServerApiBaseUrl,
                $"api/auctions/products/{product.VariantId}/report?houseId={product.HouseId}&ns={Uri.EscapeDataString(product.Namespace)}");
            if (token != _api.AccessToken || Selected != product) return;
            var points = report.Points;
            if (points.Count == 0) { Status = "该商品暂无有效的一口价历史数据。"; return; }
            double LocalTicks(AuctionTrendPoint p) => DateTime.SpecifyKind(p.TimeUtc, DateTimeKind.Utc).ToLocalTime().Ticks;
            var padding = Math.Max(TimeSpan.FromHours(1).Ticks, (points.Max(LocalTicks) - points.Min(LocalTicks)) * 0.06);
            TimeAxes[0].MinLimit = points.Min(LocalTicks) - padding;
            TimeAxes[0].MaxLimit = points.Max(LocalTicks) + padding;
            Prices = [new LineSeries<ObservablePoint> { Name = "最低单价", Stroke = new SolidColorPaint(SKColor.Parse("#A99BFF")) { StrokeThickness = 2.5f }, GeometryStroke = new SolidColorPaint(SKColor.Parse("#A99BFF")), GeometryFill = new SolidColorPaint(SKColor.Parse("#181E2B")), GeometrySize = 8, Values = points.Select(p => new ObservablePoint(LocalTicks(p), (double)p.MinimumCopper / 10000)).ToArray(), Fill = null, LineSmoothness = 0 },
                new LineSeries<ObservablePoint> { Name = "数量加权均价", Stroke = new SolidColorPaint(SKColor.Parse("#52CDB7")) { StrokeThickness = 2.5f }, GeometryStroke = new SolidColorPaint(SKColor.Parse("#52CDB7")), GeometryFill = new SolidColorPaint(SKColor.Parse("#181E2B")), GeometrySize = 8, Values = points.Select(p => new ObservablePoint(LocalTicks(p), (double)p.AverageCopper / 10000)).ToArray(), Fill = null, LineSmoothness = 0 }];
            Quantities = [new LineSeries<ObservablePoint> { Name = "在售数量", Values = points.Select(p => new ObservablePoint(LocalTicks(p), p.Quantity)).ToArray(), Fill = null, LineSmoothness = 0 }];
            var first = points[0]; var last = points[^1];
            var change = (last.MinimumCopper / first.MinimumCopper - 1) * 100;
            Summary = $"{product.Name} · {product.House} · 变体 {product.VariantId}\n"
                + $"最新最低价 {last.MinimumCopper / 10000:N2} 金 / 件；最新加权均价 {last.AverageCopper / 10000:N2} 金 / 件；最新在售 {last.Quantity:N0} 件。\n"
                + (points.Count > 1 ? $"最低价首末变化 {change:+0.00;-0.00;0.00}%；在售数量变化 {(decimal)last.Quantity - first.Quantity:+0;-0;0} 件。" : "仅有一次采集，暂不能判断走势。")
                + $"共 {points.Count} 次采集，覆盖 {points.Select(p => DateTime.SpecifyKind(p.TimeUtc, DateTimeKind.Utc).ToLocalTime().Date).Distinct().Count()} 个有数据的日期。";
            Status = "报告已生成。缺失日期不补零；折线连接采集点，不代表期间持续有报价。";
        }
        catch (Exception ex) { Status = "报告加载失败：" + ex.Message; }
        finally { Busy = false; }
    }
}



public sealed class ProductGroupNode(string label, string key) : BindableBase
{
    public string Label { get; } = label;
    public string Key { get; } = key;
    public ObservableCollection<ProductGroupNode> Children { get; } = [];
    private bool _isExpanded;
    public bool IsExpanded { get => _isExpanded; set => SetProperty(ref _isExpanded, value); }
    public void SetExpanded(bool value) { IsExpanded = value; foreach (var child in Children) child.SetExpanded(value); }
}
