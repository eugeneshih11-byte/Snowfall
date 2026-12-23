# 開發 Snowfall

[快速開始](../README.md) · [玩法與連線](Playing.md) · [Windows CI](../.github/workflows/windows.yml)

## 建置與測試

使用 Windows x64、.NET Framework 4.8、.NET 8 SDK、Visual Studio 2022 Build Tools 的 C++ 桌面工具和 Windows 10 或 11 SDK。第一次執行時需能從 NuGet 取得 .NET Framework 參考組件與格式化工具。請在儲存庫根目錄使用 PowerShell。

```powershell
dotnet tool restore
dotnet csharpier --check src tests
.\Build.ps1 -NativeTest -Test
.\tools\Pack.ps1 -Destination .\validation\Snowfall.zip
```

只要產生可攜版，執行 `.\Build.ps1` 即可。使用 `dotnet csharpier src tests` 套用固定版本的 C# 排版。打包前使用乾淨的 `dist` 資料夾，輸出的 ZIP 名稱不可與既有檔案重複。

| 檢查 | 驗證範圍 |
| --- | --- |
| `-NativeTest` | 另編原生測試程式，檢查三維水槽、跨螢幕邊界、撞牆、滾球、窗沿跌落、融合、融化和質量守恆。 |
| `-Test` | 在獨立程序載入正式 EXE 並繪製離屏畫面，再執行桌面與控制中心情境、原生介面、背景執行緒、雙程序傳球、手機斷線復原及配對測試。報告放在 `validation`。 |
| `Pack.ps1` | 核對可攜版檔案清單，再逐檔比對 ZIP 內容的 SHA-256。 |
| Windows CI | 在 Windows 建置並執行上述步驟，再測試解壓縮後的程式。 |

跨機和手機測試使用本機回送。驗收實機網路時，請用兩台裝置實際配對、各試丟一球，核對雙向收件，再中斷重連。手機瀏覽器的體感授權和桌面硬體效能也要另行確認。

## 程式結構

- `src/Snowfall.csproj` 只編譯產品。兩個專案共用 `Desktop.props` 的目標平台、來源清單和內嵌資源設定。版本只在 `src/Boot.cs` 指定，控制中心從組件讀取。
- `src/Desktop` 處理工作區、滑鼠、窗沿和工作列預覽。視窗按遮擋順序交給 `WindowSurfaces`，由它決定露出的窗沿和移除的支撐面。
- `src/Simulation` 以 `Drift` 協調每一幀。`SnowSurface` 透過 `ISurfaceMotion` 和 `ISnowWeather` 取得運動與天氣，`RollingContact` 計算接觸力，`Meltwater` 管理水量和排水，`Volume3` 串接 `native` 的三維求解器。
- `src/Rendering` 繪製雪面和雪球。`src/Controls` 包含控制中心和三維試驗場。`Tuning` 定義設定值、預設值和範圍。
- 兩套求解器只依賴 `ISnowballTransport` 的接收、送出和出口方向。`SnowLink` 處理電腦配對，`PhoneLink` 管理手機工作階段，`PhoneClients` 限制同時處理的連線並隔離單一連線的錯誤。手機頁面在 `phone/index.html`。
- `tests/Snowfall.Tests.csproj` 連結相同產品原始碼，讓既有情境能檢查模擬內部狀態，測試輔助方法只出現在測試組件。`DistributionChecks` 另載入實際發行檔，檢查內嵌資源和測試程式隔離。正式發行包不含測試程式。

## 第三方元件

Snowfall 自有程式碼採 [MIT 授權](../LICENSE)。第三方元件適用各自的授權，請保留隨附的聲明。

`vendor` 內的 Aether.Physics2D 2.2.0 是未修改的 net40 發行檔。請保留 [Ms-PL 授權及原作者聲明](../vendor/Aether-Notice.txt)。手機配對碼由 QRCoder 1.7.0 net40 在本機產生，附 [MIT 授權及作者聲明](../vendor/QRCoder-Notice.txt)。可攜版未做程式碼簽章。

體感互丟使用 [libdatachannel v0.25.0](https://github.com/paullouisageneau/libdatachannel/tree/v0.25.0) 官方 Windows x64 發行檔，未修改。原始碼與建置步驟可從該版本取得。授權條款與相依元件聲明位於 [vendor/libdatachannel](../vendor/libdatachannel)，也會合併到可攜包的 `WebRTC-Notices.txt`。
