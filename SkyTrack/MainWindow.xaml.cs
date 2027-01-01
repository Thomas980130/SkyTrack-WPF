using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.Win32;
using SkiaSharp;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SkyTrack;

public sealed class BoardRow(Flight flight) : INotifyPropertyChanged
{
    public Flight F { get; } = flight;
    public bool Completed => F.Status is "出發" or "已出發" or "已起飛" or "已到" or "已抵達" or "已降落";
    public bool Pending => !Completed && F.Status is not ("取消" or "已取消");
    public string StatusColor => F.Status switch
    {
        "準時" => "DarkGreen",
        "延遲" or "延誤" or "改時" => "#B34D00",
        "取消" or "已取消" => "Firebrick",
        _ => Completed ? "DimGray" : "Black"
    };

    public string TimeLeft(DateTime now)
    {
        if (!Pending) return Completed ? (F.Direction == "出境" ? "已出發" : "已抵達") : "航班已取消";
        var remaining = (F.Estimated ?? F.Scheduled) - now;
        string basis = F.Estimated.HasValue ? "預計" : "表訂";
        string action = F.Direction == "出境" ? "起飛" : "抵達";
        if (remaining <= TimeSpan.Zero) return $"已過{basis}{action}時間，等待機場更新";
        return $"距{basis}{action}還有 {(int)remaining.TotalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}";
    }

    public string CopyText()
    {
        string estimate = F.Estimated?.ToString("yyyy/MM/dd HH:mm") ?? "—";
        string gate = string.IsNullOrWhiteSpace(F.Gate) ? "—" : F.Gate;
        return $"{F.Number} {F.Airline}（{F.Direction}） {F.Status}\n{F.Route}  {F.City}\n" +
               $"表訂：{F.Scheduled:yyyy/MM/dd HH:mm}\n預計：{estimate}\n航廈：{F.Terminal}　機門：{gate}";
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool marked;
    public bool Checked
    {
        get => marked;
        set { marked = value; PropertyChanged?.Invoke(this, new(nameof(Checked))); }
    }
}

public partial class MainWindow : Window
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(18), DefaultRequestHeaders = { { "User-Agent", "SkyTrack/1.0 (Windows; WPF)" }, { "Accept", "text/csv, application/octet-stream, */*" } } };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly string folder;
    private readonly Func<Task<string>> download;
    private readonly HashSet<string> favorites = [];
    private List<BoardRow> rows = [], visible = [];
    private bool ready, loading;
    private string StarsPath => Path.Combine(folder, "favorites.txt");
    private string CachePath => Path.Combine(folder, "latest.csv");
    private static DateTime TaiwanNow => DateTime.UtcNow.AddHours(8);

    public MainWindow() : this(() => Client.GetStringAsync(Flights.Url),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SkyTrack"))
    { }

    // 整合測試使用獨立快取目錄，避免覆寫使用者的收藏和快取。
    public MainWindow(Func<Task<string>> fetch, string storagePath)
    {
        download = fetch;
        folder = storagePath;
        InitializeComponent();
        Direction.ItemsSource = new[] { "全部方向", "入境", "出境" };
        Mode.ItemsSource = new[] { "時段分布", "航點排行", "入出境比" };
        Direction.SelectedIndex = Mode.SelectedIndex = 0;
        try { if (File.Exists(StarsPath)) favorites.UnionWith(File.ReadAllLines(StarsPath)); }
        catch (Exception e) { Notice("無法讀取收藏", e); }
        timer.Tick += async (_, _) => await LoadAsync();
        clock.Tick += (_, _) => UpdateCountdown();
        Closed += (_, _) => { timer.Stop(); clock.Stop(); };
        Loaded += async (_, _) => { timer.Start(); clock.Start(); await LoadAsync(); };
    }

    private void Notice(string title, Exception e) =>
        MessageBox.Show(this, e.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);

    // 成功解析整份 CSV 後才取代上一次的資料。
    private async Task LoadAsync()
    {
        if (loading) return;
        loading = true;
        Sync.Text = "正在讀取…";
        try
        {
            var csv = await download();
            var data = await Task.Run(() => Flights.Parse(csv));
            Display(data);
            Sync.Text = $"●  已連線   {TaiwanNow:HH:mm:ss}";
            Message.Text = $"表訂日期 {data.Min(x => x.Scheduled):yyyy/MM/dd}  ·  點選列查看詳情，勾選後可匯出。";
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(CachePath + ".tmp", csv);
                File.Move(CachePath + ".tmp", CachePath, true);
            }
            catch (Exception) { Message.Text += "  本機快取未寫入。"; }
        }
        catch (Exception error)
        {
            Sync.Text = "●  離線";
            Message.Text = $"讀取失敗，請稍後重試。{error.Message}";
            try
            {
                if (rows.Count == 0 && File.Exists(CachePath)) Display(Flights.Parse(File.ReadAllText(CachePath)));
                if (rows.Count != 0)
                    Message.Text = $"更新失敗，保留上次資料（表訂 {rows[0].F.Scheduled:yyyy/MM/dd}），5 分鐘後自動重試。";
                else Empty.Text = "沒有可用資料，請確認網路，5 分鐘後自動重試。";
            }
            catch (Exception) { Empty.Text = "無法讀取快取，請連線後重試"; }
        }
        finally { loading = false; }
    }

    private static void Options(ComboBox box, string title, IEnumerable<string> values)
    {
        var old = box.SelectedItem as string;
        var options = values.Where(s => s != "").Distinct().Order().Prepend(title).ToArray();
        box.ItemsSource = options;
        box.SelectedIndex = Math.Max(0, Array.IndexOf(options, old));
    }

    private void Display(List<Flight> data)
    {
        ready = false;
        var marks = rows.Where(r => r.Checked).Select(r => r.F.Key).ToHashSet();
        var now = TaiwanNow;
        rows = data.OrderBy(f => f.Scheduled < now.AddMinutes(-15)).ThenBy(f => f.Scheduled)
            .Select(f => new BoardRow(f) { Checked = marks.Contains(f.Key) }).ToList();
        Total.Text = $"{rows.Count:N0}";
        Arrivals.Text = $"{data.Count(f => f.Direction == "入境"):N0}";
        Departures.Text = $"{data.Count(f => f.Direction == "出境"):N0}";
        Alerts.Text = $"{data.Count(f => f.Status is "延遲" or "改時" or "取消"):N0}";
        Options(Terminal, "全部航廈", data.Select(f => f.Terminal));
        Options(Status, "全部狀態", data.Select(f => f.Status));
        Options(Company, "航空公司", data.Select(f => f.Airline));
        ready = true;
        Apply();
    }

    private void Reset(object sender, RoutedEventArgs e)
    {
        if (!ready) return;
        ready = false;
        Query.Clear();
        OnlyStars.IsChecked = false;
        Pending.IsChecked = false;
        Period.SelectedIndex = 0;
        Direction.SelectedIndex = Terminal.SelectedIndex = Status.SelectedIndex = Company.SelectedIndex = 0;
        ready = true;
        Apply();
    }

    private void Filter(object sender, RoutedEventArgs e) { if (ready) Apply(); }
    private static bool Accept(ComboBox box, string value) => box.SelectedIndex <= 0 || box.SelectedItem as string == value;
    private void Apply()
    {
        var selected = (Board.SelectedItem as BoardRow)?.F.Key;
        visible = rows.Where(r => Accept(Direction, r.F.Direction) && Accept(Terminal, r.F.Terminal)
            && Accept(Status, r.F.Status) && Accept(Company, r.F.Airline) && r.F.Matches(Query.Text)
            && (Period.SelectedIndex <= 0 || r.F.Scheduled.Hour / 6 + 1 == Period.SelectedIndex)
            && (Pending.IsChecked != true || r.Pending)
            && (OnlyStars.IsChecked != true || favorites.Contains(r.F.Number))).ToList();
        Board.ItemsSource = visible;
        Board.SelectedItem = visible.FirstOrDefault(r => r.F.Key == selected) ?? visible.FirstOrDefault();
        if (Board.SelectedItem != null) Board.ScrollIntoView(Board.SelectedItem);
        Count.Text = $"符合 {visible.Count:N0} 筆";
        Empty.Text = "查無符合的航班";
        Empty.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateMarks();
        Draw();
    }

    private void ShowFlight(object sender, SelectionChangedEventArgs e)
    {
        var f = (Board.SelectedItem as BoardRow)?.F;
        Ticket.DataContext = f;
        UpdateCountdown();
        Ticket.Visibility = f == null ? Visibility.Collapsed : Visibility.Visible;
        Pick.Visibility = f == null ? Visibility.Visible : Visibility.Collapsed;
        if (f == null) return;
        static string Val(string s) => string.IsNullOrWhiteSpace(s) ? "—" : s;
        Star.Content = favorites.Contains(f.Number) ? "★ 已收藏" : "☆ 收藏";
        RouteInfo.Text = $"{f.Direction}  ·  {f.City}  /  {f.Airline}";
        RouteInfo.ToolTip = RouteInfo.Text;
        Services.Text = $"{f.Terminal}    機門 {Val(f.Gate)}    " +
            (f.Direction == "入境" ? $"行李轉盤 {Val(f.Belt)}" : $"報到櫃台 {Val(f.Counter)}");
        Movement.Text = $"{f.Scheduled:MM/dd}   {Val(f.Aircraft)}   ·   {f.Status}  {f.Movement}";
        Movement.ToolTip = $"表訂 {f.Scheduled:yyyy/MM/dd HH:mm:ss}\n預計 {f.Estimated:yyyy/MM/dd HH:mm:ss}\n{Movement.Text}";
    }

    private void UpdateCountdown()
    {
        Countdown.Text = (Board.SelectedItem as BoardRow)?.TimeLeft(TaiwanNow) ?? "";
    }

    private void CopyFlight(object sender, RoutedEventArgs e)
    {
        if (Board.SelectedItem is not BoardRow row) return;
        try
        {
            Clipboard.SetText(row.CopyText());
            Message.Text = $"已複製 {row.F.Number} 航班資訊，可按 Ctrl + V 貼上。";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Message.Text = "剪貼簿忙碌中，請稍後再試。";
        }
    }

    private void Favorite(object sender, RoutedEventArgs e)
    {
        if (Ticket.DataContext is not Flight f) return;
        if (!favorites.Add(f.Number)) favorites.Remove(f.Number);
        Star.Content = favorites.Contains(f.Number) ? "★ 已收藏" : "☆ 收藏";
        if (OnlyStars.IsChecked == true) Apply();
        try { Directory.CreateDirectory(folder); File.WriteAllLines(StarsPath, favorites); }
        catch (Exception ex) { Notice("本次收藏無法永久儲存", ex); }
    }

    private void Mark(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: BoardRow r } cb) r.Checked = cb.IsChecked == true;
        UpdateMarks();
    }
    private void SelectAllRows(object sender, RoutedEventArgs e)
    {
        foreach (var r in visible) r.Checked = All.IsChecked == true;
        UpdateMarks();
    }
    private void ClearMarks(object sender, RoutedEventArgs e)
    {
        foreach (var r in rows) r.Checked = false;
        UpdateMarks();
    }
    private void UpdateMarks()
    {
        int count = visible.Count(r => r.Checked);
        All.IsChecked = count > 0 && count == visible.Count;
        Marks.Text = $"已勾選 {count} 筆  ·  僅匯出目前結果";
    }
    private async void Save(object sender, RoutedEventArgs e)
    {
        var chosen = visible.Where(r => r.Checked).Select(r => r.F).ToArray();
        if (chosen.Length == 0) { MessageBox.Show(this, "請先勾選要匯出的航班。", "SkyTrack"); return; }
        string ext = (string)((Button)sender).Tag;
        var dialog = new SaveFileDialog
        {
            Filter = $"{ext.ToUpper()}|*.{ext}",
            DefaultExt = ext,
            FileName = $"SkyTrack_{TaiwanNow:yyyyMMdd_HHmmss}.{ext}"
        };
        if (dialog.ShowDialog(this) != true) return;
        var path = dialog.FileName;
        try
        {
            await Task.Run(() => Flights.Export(path, chosen));
            Message.Text = $"成功匯出 {chosen.Length} 筆至 {path}";
        }
        catch (Exception ex) { Notice("匯出失敗", ex); }
    }

    private void ModeChanged(object sender, SelectionChangedEventArgs e) { if (ready) Draw(); }
    private void Draw()
    {
        var flights = visible.Select(r => r.F).ToList();
        bool pie = Mode.SelectedIndex == 2;
        Chart.Visibility = !pie && flights.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Pie.Visibility = pie && flights.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (flights.Count == 0) { Legend.Text = "查無資料"; return; }
        static SolidColorPaint Paint(string color) => new(SKColor.Parse(color));
        const string blue = "#2876DE", green = "#0BB89D";
        if (pie)
        {
            var arrivals = flights.Count(f => f.Direction == "入境");
            var departures = flights.Count - arrivals;
            Pie.Series = new ISeries[] {
                new PieSeries<int> { Name = "A", Values = [arrivals], Fill = Paint(blue), InnerRadius = 40 },
                new PieSeries<int> { Name = "D", Values = [departures], Fill = Paint(green), InnerRadius = 40 }
            };
            Legend.Text = $"藍 入境 {arrivals}  ({(double)arrivals / flights.Count:P0})     綠 出境 {departures}  ({(double)departures / flights.Count:P0})";
            return;
        }
        bool rank = Mode.SelectedIndex == 1;
        var labels = rank ? flights.GroupBy(f => f.Code).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Take(6).Select(g => g.Key).ToArray() : Enumerable.Range(0, 8).Select(i => $"{i * 3:00}").ToArray();
        ColumnSeries<int> Bars(string direction, string color) => new()
        {
            Name = direction == "入境" ? "A" : "D",
            Fill = Paint(color),
            MaxBarWidth = 22,
            Values = labels.Select(label => flights.Count(f => f.Direction == direction &&
                (rank ? f.Code : $"{f.Scheduled.Hour / 3 * 3:00}") == label)).ToArray()
        };
        Chart.XAxes = [new Axis { Labels = labels, TextSize = 12, ForceStepToMin = true, MinStep = 1 }];
        Chart.YAxes = [new Axis { MinLimit = 0, MinStep = 1, TextSize = 12, SeparatorsPaint = new SolidColorPaint(SKColors.LightGray, 1) }];
        Chart.Series = new ISeries[] { Bars("入境", blue), Bars("出境", green) };
        Legend.Text = "藍 入境    綠 出境    /    " + (rank ? "前六大航點（班次）" : "每 3 小時（班次）");
    }
}

