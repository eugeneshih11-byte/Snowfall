# 開發 Snowfall

手機回歸測試使用 Node.js、Playwright 和 Chromium。安裝後在專案根目錄執行 `node tests/PhonePage.cjs`。測試使用模擬感測器及來球封包，實機 Safari 權限、無線網路延遲與觸控手感仍需另驗。

[快速開始](../README.md) · [玩法與連線](Playing.md) · [Windows CI](../.github/workflows/windows.yml)

## Direct3D 11 繪圖與比較測試

Windows SDK 的 x64 fxc.exe 在建置時編譯 native/Desktop.hlsl，輸出到 native/obj 並嵌入 SnowVolume.dll。使用者不需另裝著色器編譯器。DesktopGpu.h 使用硬體裝置和單一模擬執行緒。每幀上傳球與雪水資料，深度和表面處理留在 GPU，最後透過 staging texture 讀回預乘透明度的 BGRA 圖片交給 WPF。讀回有同步成本。

執行 ./Build.ps1 -NativeTest -Test，再執行 ./native/Verify3D.exe --gpu。後者要求真的硬體裝置，對同一場景交替計時，每組 40 次，包含上傳和讀回。一般原生測試在無硬體的 runner 只驗證自動備援，不能當作硬體測試。裝置失效路徑使用注入的 HRESULT 測試。

在 x64 Developer PowerShell 中分別建置 RC9 與本版。只載入自己建置、信任的 DLL。以下比較 1920 × 1008 桌面、914 × 480 輸出的固定步長測試，逐步核對統計量和全部可見球的狀態。耗時包含原生求解與繪圖，不含 WPF 合成和無線網路。

    cl.exe /nologo /EHsc /std:c++17 /O2 /MT /Fe:validation/CompareGpu.exe /Fo:validation/CompareGpu.obj tests/CompareGpu.cpp
    ./validation/CompareGpu.exe (Resolve-Path ../rc9/dist/SnowVolume.dll).Path (Resolve-Path ./dist/SnowVolume.dll).Path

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
| `-Test` | 在獨立程序載入正式 EXE 並繪製離屏畫面，再執行桌面與控制中心情境、原生介面、背景執行緒、雙程序傳球、手機斷線復原及配對測試。獨立子程序再驗證感測元件缺檔、格式錯誤、缺少匯出函式與缺少相依 DLL，並確認觸控可用。報告放在 `validation`。 |
| `Pack.ps1` | 核對可攜版檔案清單，再逐檔比對 ZIP 內容的 SHA-256。 |
| Windows CI | 在 Windows 建置並執行上述步驟，比對五組固定回放，再測試解壓縮後的程式。 |

跨機和手機測試使用本機回送。驗收實機網路時，請用兩台裝置實際配對、各試丟一球，核對雙向收件，再中斷重連。手機瀏覽器的動作感測權限和桌面硬體效能也要另行確認。

## 比對手感

固定基準來自修改前的 [v18.1.0 提交](https://github.com/eugeneshih11-byte/Snowfall/commit/55f80b72b4f2a913ceb8d494625f587f1bc1aea6)。[基準清單](../tests/replay-v18.1.0.json) 保存五個二進位檔案的 SHA-256。Windows CI 在同一台執行器建置指定提交和待測提交，先確認舊版仍符合固定基準，再逐檔比對兩版。缺少檔案、空檔、雜湊不同或任一步驟失敗，都會使 CI 失敗。

在專案根目錄執行以下指令可直接比對固定基準。

```powershell
.\Build.ps1 -Test
.\tests\bin\Release\net48\Snowfall.Tests.exe --replay .\validation\candidate
if ($LASTEXITCODE) { throw 'Replay failed' }
.\tools\Compare-Replay.ps1 -Candidate .\validation\candidate
```

排查失敗時，另取指定的舊提交，使用同一套工具建置並回放到另一個資料夾。先單獨驗證舊提交，再以 `-Baseline <舊版結果目錄> -Candidate <新版結果目錄>` 比較。若舊提交也不符，先檢查工具鏈及執行環境。請勿以待測輸出覆寫固定基準。

- 2D 分別以 24、60、120 Hz 取樣六秒，包含滾球、偏心抓取、拋出、暴風雪、搖動、窗沿移動、接球和日照。記錄雪球和碎片的狀態、雪面高度及融水收支。
- 3D 在流暢與自訂兩種模式各跑 180 幀。每幀等求解器完成，再記錄雪球的位置、速度、半徑及粒子統計。
- 需要精確重現時，兩次執行請使用同一台電腦、相同執行環境和相同原生建置設定。跨硬體的浮點運算可能略有差異。這些記錄不涵蓋螢幕更新延遲、網路延遲或使用者主觀感受。

## 程式結構

- `src/Snowfall.csproj` 只編譯產品。兩個專案共用 `Desktop.props` 的目標平台、來源清單和內嵌資源設定。版本只在 `src/Boot.cs` 指定，控制中心從組件讀取。
- `src/Desktop` 處理工作區、滑鼠、窗沿和工作列預覽。視窗按遮擋順序交給 `WindowSurfaces`，由它決定露出的窗沿和移除的支撐面。
- `Drift` 組裝桌面元件、分派輸入並推進每一幀。`SurfaceSet` 保存雪面與遮擋範圍，`WeatherCycle` 管理日照和風暴，`Precipitation` 推進會改變積雪的雪花。`SkyRenderer` 的飛雪使用獨立亂數來源。
- `SnowGesture` 和 `VolumeScene` 實作 `ISnowballPointer`，負責兩種模式的選取、抓取、拖曳與放手。`VolumeScene` 也管理三維求解器 `Volume3`、窗沿編號和畫面更新。
- `PlanarScene` 每幀取樣一次滑鼠，以固定 180 Hz 執行物理步進。`BodyWorld` 管理 Aether 剛體和地形，`RollingContact` 計算接觸力，`ContactRules` 記錄碰撞，在求解器解鎖並處理傳球、碎裂後才執行融合。`SnowDebris` 將碎片體積送回雪面，`Meltwater` 管理融水與排水。
- `native/Snow3D.cpp` 保留 C 介面與 `Sim` 的時間步進。雪和水的質量由 `SnowMaterial` 管理，`SceneSources` 控制降雪與試驗場初始條件，`LedgeField` 更新窗沿。`BallGesture` 分配拖曳輸入，`GlobeSolver` 解算雪球，`GrainSolver` 透過 `NeighborGrid` 計算粒子接觸和流體作用。`SurfaceRenderer` 負責重建曲面，並與求解器共用 `SceneJobs`。
- `Volume3.Check` 在載入時逐一比對五種記錄的大小及每個欄位的名稱、型別、位移。原生端使用 `BridgeLayout.h` 取得編譯器計算的位移。測試會故意交換兩個同型別欄位，並以同一批飛行資料對照 C# 和 C++ 兩端的判定。
- `src/Rendering` 的 `SceneRenderer` 安排各層畫面與裁切範圍，`SnowRenderer` 繪製雪面和雪球。`src/Controls` 包含控制中心和三維試驗場。`Tuning` 定義設定值、預設值和範圍。
- 兩套求解器只依賴 `ISnowballTransport` 的接收、送出和出口方向。`SnowLink` 處理電腦配對，`PhoneLink` 管理手機工作階段，`PhoneClients` 限制同時處理的連線並隔離單一連線的錯誤。手機頁面在 `phone/index.html`。
- `tests/Snowfall.Tests.csproj` 連結相同產品原始碼，讓既有情境能檢查模擬內部狀態，測試輔助方法只出現在測試組件。`DistributionChecks` 另載入實際發行檔，檢查內嵌資源和測試程式隔離。正式發行包不含測試程式。

## 第三方元件

Snowfall 自有程式碼採 [MIT 授權](../LICENSE)。第三方元件適用各自的授權，請保留隨附的聲明。

`vendor` 內的 Aether.Physics2D 2.2.0 是未修改的 net40 發行檔。請保留 [Ms-PL 授權及原作者聲明](../vendor/Aether-Notice.txt)。手機配對碼由 QRCoder 1.7.0 net40 在本機產生，附 [MIT 授權及作者聲明](../vendor/QRCoder-Notice.txt)。可攜版未做程式碼簽章。

重力模式互丟使用 [libdatachannel v0.25.0](https://github.com/paullouisageneau/libdatachannel/tree/v0.25.0) 官方 Windows x64 發行檔，未修改。原始碼與建置步驟可從該版本取得。授權條款與相依元件聲明位於 [vendor/libdatachannel](../vendor/libdatachannel)，也會合併到可攜包的 `WebRTC-Notices.txt`。
