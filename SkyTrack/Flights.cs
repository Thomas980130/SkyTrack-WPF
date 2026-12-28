using ClosedXML.Excel;
using Microsoft.VisualBasic.FileIO;
using System.Globalization;
using System.IO;
using System.Text;

namespace SkyTrack;

// 每筆代表機場發布的一個航班班號，聯營班號各自保留。
public sealed record Flight(string Terminal, string Direction, string Airline, string Number,
    string Gate, DateTime Scheduled, DateTime? Estimated, string Code, string City,
    string English, string Status, string Aircraft, string Belt, string Counter, string Movement)
{
    public string Key => $"{Scheduled:yyyyMMdd}|{Direction}|{Number}";
    public string Route => Direction == "入境" ? $"{Code}   →   TPE" : $"TPE   →   {Code}";
    public string Place => $"{City}  {Code}";
    public string Time => Scheduled.ToString("HH:mm");
    public string Estimate => Estimated?.ToString("HH:mm") ?? "—";
    public string Color => Status switch
    {
        "取消" => "#C53050",
        "延遲" or "改時" => "#AC5308",
        "準時" => "#00816C",
        _ => "#42649D"
    };
    public string Tint => Status switch
    {
        "取消" => "#FFE8EE",
        "延遲" or "改時" => "#FFF0D9",
        "準時" => "#DDF7F0",
        _ => "#E9F0FF"
    };
    // 使用完整日期計算跨午夜的時間差，保留機場原始狀態。
    public int? Minutes => Status == "取消" || Estimated is null ? null :
        (int)(Estimated.Value.Ticks / TimeSpan.TicksPerMinute - Scheduled.Ticks / TimeSpan.TicksPerMinute);
    public string Difference => Minutes is int m ? $"{m:+0;-0;0} 分" : "—";
    public bool Matches(string q) => string.IsNullOrWhiteSpace(q) ||
        $"{Number} {Airline} {Place} {English} {Gate}".Contains(q.Trim(), StringComparison.OrdinalIgnoreCase);
}

public static class Flights
{
    public const string Url = "https://odp.taoyuan-airport.com/dataset/2023081816?format=csv";
    private static DateTime? Timestamp(string date, string time) =>
        DateTime.TryParseExact($"{date} {time}", ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var result) ? result : null;

    public static List<Flight> Parse(string csv)
    {
        // 依欄名取值，不受欄位順序與引號內的逗號影響。
        using var parser = new TextFieldParser(new StringReader(csv.TrimStart('\uFEFF')));
        parser.SetDelimiters(",");
        var header = parser.ReadFields() ?? throw new InvalidDataException("航班資料為空");
        var index = header.Select((name, i) => (name, i)).ToDictionary(x => x.name, x => x.i);
        List<Flight> result = [];
        while (!parser.EndOfData)
        {
            var row = parser.ReadFields();
            if (row == null) break;
            string Get(string key) => row[index[key]].Trim();
            if (row.Length < header.Length || Get("種類") is not ("A" or "D") ||
                Timestamp(Get("表訂日期"), Get("表訂時間")) is not DateTime scheduled) continue;
            result.Add(new(Get("航廈"), Get("種類") == "A" ? "入境" : "出境", Get("航空公司中文"),
                Get("航空公司代碼") + Get("班次"), Get("機門"), scheduled,
                Timestamp(Get("預計日期"), Get("預計時間")), Get("往來地點"), Get("往來地點中文"),
                Get("往來地點英文"), Get("航班狀態"), Get("機型"), Get("行李轉盤"), Get("報到櫃台"), Get("航班動態中文")));
        }
        return result.Count > 0 ? result : throw new InvalidDataException("沒有可識別的航班");
    }

    public static void Export(string path, IReadOnlyCollection<Flight> rows)
    {
        if (rows.Count == 0) throw new InvalidOperationException("尚未選取航班");
        string[] titles = ["航班", "方向", "航空公司", "航廈", "機門", "城市", "機場代碼", "表訂", "預計",
            "時間差(分鐘)", "狀態", "動態", "機型", "轉盤", "報到櫃台"];
        var data = rows.Select(f => new string[] { f.Number, f.Direction, f.Airline, f.Terminal, f.Gate,
            f.City, f.Code, f.Scheduled.ToString("yyyy-MM-dd HH:mm:ss"), f.Estimated?.ToString("yyyy-MM-dd HH:mm:ss") ?? "",
            f.Minutes?.ToString() ?? "", f.Status, f.Movement, f.Aircraft, f.Belt, f.Counter }).Prepend(titles);
        if (Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("桃園機場航班");
            int n = 0;
            foreach (var row in data)
            {
                n++;
                for (int i = 0; i < row.Length; i++)
                {
                    var cell = sheet.Cell(n, i + 1);
                    if (i == 9 && int.TryParse(row[i], out var minutes)) cell.Value = minutes;
                    else cell.Value = row[i];
                }
            }
            sheet.RangeUsed()!.SetAutoFilter();
            var head = sheet.Range(1, 1, 1, titles.Length);
            head.Style.Fill.BackgroundColor = XLColor.FromHtml("#182D52");
            head.Style.Font.FontColor = XLColor.White;
            head.Style.Font.Bold = true;
            sheet.SheetView.FreezeRows(1);
            sheet.Columns(1, titles.Length).Width = 17;
            sheet.Columns(8, 9).Width = 24;
            book.SaveAs(path);
            return;
        }
        static string Quote(string value)
        {
            if (value.Length > 0 && "=+-@".Contains(value[0]) && !int.TryParse(value, out _))
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        foreach (var row in data) writer.WriteLine(string.Join(",", row.Select(Quote)));
    }
}
