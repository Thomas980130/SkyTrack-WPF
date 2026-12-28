# SkyTrack ｜ 桃園國際機場航班監控系統

使用 C#、WPF 與 .NET 8 開發的期末專題。旅客或接機者可以查找航班、比較表訂與預計時間、追蹤常用班號，並將選定的航班匯出。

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

## 操作示例

- **接機**　搜尋 NRT，再選入境。點一列看機門、轉盤及動態。按「收藏」可按班號跨日追蹤，再按一次可移除。
- **比較**　從右下方切換時段分布、前六大航點、入出境比。統計圖跟著篩選結果變動，頂部四項數字保留全體資料。預設將最近 15 分鐘以後的班次排在前面，可按欄名排序。
- **另存**　勾選列首方框或欄首全選。匯出 CSV 或 Excel 時只包含目前篩選結果內已勾選的航班。清除篩選會重新顯示其他勾選，按「取消勾選」可以全部清空。
- **資料更新**　預設每 5 分鐘更新，也能手動重新讀取。右上角顯示本機成功取得資料的臺灣時間。更新失敗會標示離線並保留前次資料。快取與收藏位於 `%LOCALAPPDATA%\SkyTrack`。

![勾選出境航班](docs/departures.png)
![搜尋成田航班](docs/narita.png)

## 資料與限制

資料由桃園國際機場股份有限公司提供，依[政府資料開放授權條款第 1 版](https://data.gov.tw/license)使用。官方資料集標示每 5 分鐘更新，實際異動依機場發布為準。報告截圖為 2026 年 12 月 28 日的資料。

依來源每筆班號計數，聯營航班可能對應同一架次。時間差以完整日期的分鐘數相減，負值表示提早。取消或無預計時間顯示「—」。異動統計只計算機場標示為「改時、延遲、取消」的記錄。航班狀態以機場及航空公司公告為準。

## 專案結構

| 檔案 | 內容 |
| --- | --- |
| SkyTrack/MainWindow.xaml | 看板、明細卡、圖表與選擇控制項 |
| SkyTrack/MainWindow.xaml.cs | 非同步下載、定時更新、離線快取、篩選與圖表 |
| SkyTrack/Flights.cs | 航班模型、CSV 解析、時間差、兩種匯出 |
| Tests/Program.cs | 可獨立執行的資料與 WPF 整合測試 |

```powershell
dotnet run --project Tests
dotnet run --project Tests -- --screens
```

第二個命令需要 Windows 桌面與網路，會重寫 docs 的三張畫面，並在 .local 產生測試檔案。測試使用至少三筆出境資料和 NRT 航班，來源沒有這些班次時需換用有效條件。

## 參考與套件

- 參考 [chendh 的 AQI 範例 6](https://github.com/chendh/2026_WpfApp6/tree/ver2) 中的資料擷取與圖表切換概念。本專案另行設計機場看板、收藏、篩選及檔案輸出。
- [LiveCharts2 WPF 2.0.5](https://www.nuget.org/packages/LiveChartsCore.SkiaSharpView.WPF/2.0.5) 繪製分組直條圖及圓環圖。
- [ClosedXML 0.105.1](https://www.nuget.org/packages/ClosedXML/0.105.1) 產生 .xlsx，不需安裝 Excel。
- 開發過程使用 AI 協助程式撰寫、測試與文件整理。
