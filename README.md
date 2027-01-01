# SkyTrack 桃園國際機場航班查詢系統

這是我用 C#、WPF 和 .NET 8 製作的期末專題。到桃園機場接人時，就算只知道對方從哪個城市飛來，也可以用 SkyTrack 找出班機，確認預計抵達時間、航廈和行李轉盤。

程式啟動時用 `HttpClient` 發送 HTTPS GET 請求，下載桃園機場的公開 CSV，不需要 API 金鑰。之後每 5 分鐘自動更新，右上角顯示上次成功讀取的臺灣時間。

[期末報告與程式碼附錄](output/pdf/SkyTrack.pdf) · [政府資料開放平臺](https://data.gov.tw/dataset/26194) · [下載機場 CSV](https://odp.taoyuan-airport.com/dataset/2023081816?format=csv)

![航班總覽](docs/board.png)

## 在 Visual Studio 執行

1. 使用 Windows 10 版本 2004 或更新版本，安裝 Visual Studio 的「.NET 桌面開發」工作負載與 .NET 8 Desktop Runtime。
2. 開啟 `SkyTrack.sln`，等待 NuGet 還原。首次建置需要連線。
3. 按 F5 或 Ctrl+F5。啟動後自動讀取桃園機場 CSV，不需 API 金鑰。

也可以在專案根目錄執行以下命令。

```powershell
dotnet build SkyTrack.sln -c Release
dotnet run --project SkyTrack
```

## 功能介紹

### 查詢班機與查看倒數

搜尋班號、城市、機場代碼、航空公司或機門，再依方向、航廈、航班狀態及表訂時段篩選。勾選「只看未起飛／未抵達」可排除已出發、已抵達及取消的航班。

點選一列就能查看航班詳細資料。倒數每秒更新，優先使用預計時間，沒有預計時間才使用表訂時間。若時間已過，程式會提示等待機場更新。

![查看未抵達航班與倒數](docs/pending.png)

| 狀態顏色 | 意義 |
| --- | --- |
| 綠色 | 準時 |
| 橘色 | 改時、延遲或延誤 |
| 紅色 | 取消 |
| 灰色 | 已出發或已抵達 |

按「收藏」可保存班號，之後勾選「只看收藏」就能找回。按「複製資訊」可將航線、時間和機門等內容貼到訊息中。

### 比較航班統計

例如搜尋東京成田機場代碼 `NRT`，本次示範找到 92 筆，其中入境 45 筆、出境 47 筆。圖表依篩選結果重新計算，視窗頂端保留全日總數。

- **時段分布**　每三小時一組，對照入境與出境班次。
- **航點排行**　依各機場的入境與出境合計班次，列出前六名。
- **入出境比**　以圓環圖顯示兩個方向的筆數與百分比。

![搜尋成田航班與入出境比](docs/narita.png)

### 匯出指定航班

勾選每列左邊的方框，或用表頭全選，再按「匯出 CSV」或「匯出 Excel」。下圖勾選了 3 筆出境航班，存檔後只會包含這 3 筆。被其他篩選條件隱藏的勾選列不會匯出。

![勾選出境航班](docs/departures.png)

## 資料與限制

資料由桃園國際機場股份有限公司提供，依[政府資料開放授權條款第 1 版](https://data.gov.tw/license)使用。截圖取自 2026 年 12 月 30 日的實機測試。連線失敗時程式會標示離線，並嘗試顯示上次成功下載的資料。快取與收藏保存在 `%LOCALAPPDATA%\SkyTrack`。

依來源每筆班號計數，聯營航班可能對應同一架次。時間差以完整日期的分鐘數相減，負值表示提早。取消或無預計時間顯示「—」。異動統計只計算機場標示為「改時、延遲、取消」的記錄。航班狀態以機場及航空公司公告為準。

## 專案結構

| 檔案 | 內容 |
| --- | --- |
| SkyTrack/MainWindow.xaml | 航班列表、詳細資料、篩選與圖表介面 |
| SkyTrack/MainWindow.xaml.cs | 非同步下載、定時更新、離線快取、篩選與圖表 |
| SkyTrack/Flights.cs | 航班模型、CSV 解析、時間差、兩種匯出 |
| Tests/Program.cs | 可獨立執行的資料與 WPF 整合測試 |

```powershell
dotnet run --project Tests
dotnet run --project Tests -- --screens
```

第二個命令需要 Windows 桌面與網路，會在 `output/basic` 產生操作截圖，在 `.local` 產生測試檔案。測試使用至少三筆出境資料和 NRT 航班，來源沒有這些班次時需換用有效條件。

## 參考與套件

- 參考 [chendh 的 AQI 範例 6](https://github.com/chendh/2026_WpfApp6/tree/ver2) 中的資料擷取與圖表切換概念。本專案另行設計機場看板、收藏、篩選及檔案輸出。
- [LiveCharts2 WPF 2.0.5](https://www.nuget.org/packages/LiveChartsCore.SkiaSharpView.WPF/2.0.5) 繪製分組直條圖及圓環圖。
- [ClosedXML 0.105.1](https://www.nuget.org/packages/ClosedXML/0.105.1) 產生 .xlsx，不需安裝 Excel。
- 開發過程使用 AI 協助程式撰寫、測試與文件整理。
