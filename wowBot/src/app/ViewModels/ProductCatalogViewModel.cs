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
    private string _appliedSearch = "";
    private ISeries[] _prices = [], _quantities = [];
    public ProductCatalogViewModel(AuthenticationClient api, BotSettings settings)
    {
        _api = api; _settings = settings;
        SearchCommand = new DelegateCommand(async () => { _page = 1; _appliedSearch = Search.Trim(); await LoadAsync(); }, () => !Busy).ObservesProperty(() => Busy);
        PreviousCommand = new DelegateCommand(async () => { _page--; await LoadAsync(); }, () => !Busy && _page > 1).ObservesProperty(() => Busy);
        NextCommand = new DelegateCommand(async () => { _page++; await LoadAsync(); }, () => !Busy && _page * 50 < _total).ObservesProperty(() => Busy);
        ReportCommand = new DelegateCommand(async () => await ReportAsync(), () => !Busy && Selected != null).ObservesProperty(() => Busy).ObservesProperty(() => Selected);
    }
    public ObservableCollection<AuctionProductResponse> Products { get; } = [];
    public string Search { get; set; } = "";
    private int _selectedTabIndex; public int SelectedTabIndex { get => _selectedTabIndex; set => SetProperty(ref _selectedTabIndex, value); }
    public AuctionProductResponse? Selected { get => _selected; set { if (SetProperty(ref _selected, value)) ClearReport(); } }
    public bool Busy { get => _busy; private set => SetProperty(ref _busy, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }
    public string PageSummary => $"第 {_page} 页 · 共 {_total:N0} 条商品档案";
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
    public DelegateCommand PreviousCommand { get; }
    public DelegateCommand NextCommand { get; }
    public DelegateCommand ReportCommand { get; }
    private void ClearReport() { Prices = []; Quantities = []; Summary = "请在商品 Tab 选中商品并点击查看分析。"; }
    private async Task LoadAsync()
    {
        Busy = true; Products.Clear(); Selected = null; ClearReport();
        var token = _api.AccessToken;
        try
        {
            var result = await _api.GetAsync<AuctionPageResponse<AuctionProductResponse>>(_settings.ServerApiBaseUrl,
                $"api/auctions/products?search={Uri.EscapeDataString(_appliedSearch)}&page={_page}&pageSize=50");
            if (token != _api.AccessToken) return;
            foreach (var product in result.Items) Products.Add(product);
            _total = result.TotalCount;
            Status = _total == 0 ? "没有找到商品，请先上传拍卖行数据。" : "选中商品后，可查看该变体在此拍卖行的历史报告。";
        }
        catch (Exception ex) { _total = 0; Status = "查询失败：" + ex.Message; }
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


