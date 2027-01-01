using ClosedXML.Excel;
using SkyTrack;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

static class Program
{
    static void Check(bool ok, string test)
    {
        if (!ok) throw new Exception(test);
        Console.WriteLine($"PASS {test}");
    }

    [STAThread]
    static void Main(string[] args)
    {
        const string sample = """
航廈,種類,航空公司代碼,航空公司中文,班次,機門,表訂日期,表訂時間,預計日期,預計時間,往來地點,往來地點英文,往來地點中文,航班狀態,機型,其他航點,行李轉盤,報到櫃台,航班動態中文,航班動態英文
T1,D,XX,測試航空, 123,B1,2026-12-28,23:50:00,2026-12-29,00:12:00,AAA,"City, West",測試,改時,A320,,,01,,
T2,A,XX,測試航空, 124,B2,2026-12-28,05:30:00,,,BBB,City,測試,取消,A320,,05,,,
""";
        var test = Flights.Parse(sample);
        var outbound = new BoardRow(test[0]);
        Check(outbound.TimeLeft(test[0].Scheduled).Contains("00:22:00"), "overnight countdown");
        Check(outbound.CopyText().Contains("XX123") && outbound.CopyText().Contains("B1") &&
            outbound.CopyText().Contains("2026/12/29 00:12"), "copy content");
        Check(!new BoardRow(test[1]).Pending && !new BoardRow(test[0] with { Status = "出發" }).Pending, "exclude finished");
        Check(new BoardRow(test[0] with { Estimated = null }).TimeLeft(test[0].Scheduled.AddMinutes(-1)).Contains("表訂起飛還有 00:01:00"), "scheduled fallback");
        Check(test.Count == 2 && test[0].English == "City, West", "quoted CSV");
        Check(test[0].Minutes == 22 && test[1].Minutes == null, "midnight + cancellation");
        Check(test[0].Matches("xx123") && !test[1].Matches("xx123"), "search");
        var dir = Path.Combine(Environment.CurrentDirectory, ".local");
        Directory.CreateDirectory(dir);
        VerifyExport(dir, test.Take(1).ToList());
        if (!args.Contains("--screens")) return;
        // 以實際 WPF 視覺樹輸出報告截圖。此測試需可連線的 Windows 桌面。
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var w = new MainWindow();
        w.ContentRendered += async (_, _) =>
        {
            try
            {
                T Find<T>(string name) => (T)w.FindName(name);
                var board = Find<DataGrid>("Board");
                for (int i = 0; i < 100 && board.Items.Count == 0; i++) await Task.Delay(250);
                Console.WriteLine(Find<TextBlock>("Message").Text); Check(board.Items.Count > 0, "flight board loaded");
                Console.WriteLine(Find<TextBlock>("Sync").Text + " / " + board.Items.Count);
                async Task Capture(string name)
                {
                    await Task.Delay(850);
                    await w.Dispatcher.InvokeAsync(w.UpdateLayout, DispatcherPriority.ApplicationIdle);
                    var surface = (FrameworkElement)w.Content;
                    var bmp = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(surface);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bmp));
                    Directory.CreateDirectory("output/basic");
                    using var output = File.Create(Path.Combine("output/basic", name + ".png"));
                    encoder.Save(output);
                }
                await Capture("board");
                var period = Find<ComboBox>("Period");
                var pending = Find<CheckBox>("Pending");
                var total = board.Items.Count;
                int sum = 0;
                for (int i = 1; i <= 4; i++)
                {
                    period.SelectedIndex = i;
                    sum += board.Items.Count;
                    Check(board.Items.Cast<BoardRow>().All(r => r.F.Scheduled.Hour / 6 == i - 1), $"period {i}");
                }
                Check(sum == total, "full day coverage");
                period.SelectedIndex = 0;
                pending.IsChecked = true;
                Check(board.Items.Cast<BoardRow>().All(r => r.Pending), "pending filter");
                if (board.Items.Count > 0) await Capture("pending");
                pending.IsChecked = false;
                var mode = Find<ComboBox>("Mode");
                mode.SelectedIndex = 1;
                Find<ComboBox>("Direction").SelectedIndex = 2;
                var result = board.Items.Cast<BoardRow>().ToList();
                Check(result.Count >= 3 && result.All(r => r.F.Direction == "出境"), "direction filter");
                foreach (var r in result.Take(3)) r.Checked = true;
                Find<TextBox>("Query").Text = " ";
                await Capture("departures");
                VerifyExport(dir, result.Where(r => r.Checked).Select(r => r.F).ToList());
                Find<ComboBox>("Direction").SelectedIndex = 0;
                mode.SelectedIndex = 2;
                Find<TextBox>("Query").Text = "NRT";
                Check(board.Items.Count > 0 && board.Items.Cast<BoardRow>().All(r => r.F.Matches("NRT")), "NRT filter");
                await Capture("narita");
                Find<TextBox>("Query").Text = "no-such-flight";
                Check(board.Items.Count == 0, "empty result");
                File.WriteAllText(Path.Combine(dir, "latest.csv"), sample);
                var offline = new MainWindow(() => Task.FromException<string>(new IOException("offline")), dir);
                offline.Show();
                await Task.Delay(350);
                Check(((DataGrid)offline.FindName("Board")).Items.Count == 2 &&
                    ((TextBlock)offline.FindName("Sync")).Text.Contains("離線"), "offline cache");
                offline.Close();
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
            finally { w.Close(); app.Shutdown(); }
        };
        app.Run(w);
    }
    static void VerifyExport(string dir, List<Flight> rows)
    {
        string path = Path.Combine(dir, $"export-{rows.Count}");
        Flights.Export(path + ".csv", rows);
        Flights.Export(path + ".xlsx", rows);
        var csv = File.ReadAllLines(path + ".csv", Encoding.UTF8);
        using var book = new XLWorkbook(path + ".xlsx");
        var sheet = book.Worksheet(1);
        Check(csv.Length == rows.Count + 1 && sheet.RowsUsed().Count() == csv.Length &&
            rows.Select((r, i) => csv[i + 1].StartsWith($"\"{r.Number}\"") &&
              sheet.Cell(i + 2, 1).GetString() == r.Number).All(b => b), $"CSV/XLSX subset {rows.Count}");
    }
}

